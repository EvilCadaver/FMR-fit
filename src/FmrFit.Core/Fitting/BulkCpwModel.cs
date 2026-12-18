using System.Numerics;

namespace FmrFit.Core.Fitting;

/// <summary>
/// Direction of the DC field for a bulk uniaxial crystal lying flat on a coplanar waveguide (CPW), with its easy axis c
/// in plane along the sample's long edge x (y in plane across it, z along the CPW normal).
/// </summary>
public enum CpwConfiguration
{
    /// <summary>H in plane, perpendicular to c (along y). Saturated above H_s = H_K + N·J.</summary>
    A,

    /// <summary>H in plane, parallel to c (along x). Saturated above N·J.</summary>
    B,
}

/// <summary>
/// Inputs of <see cref="BulkCpwModel"/>, in the model's units: fields in kOe, J = 4πM_s in kG, frequency in GHz.
/// </summary>
/// <param name="AnisotropyFieldKOe">H_K = 2K_u/M_s (kOe).</param>
/// <param name="PolarizationKG">J = 4πM_s (kG); numerically adds to fields in kOe.</param>
/// <param name="GFactor">Spectroscopic g factor; γ/2π = 1.39962·g GHz/kOe.</param>
/// <param name="Damping">Gilbert damping α.</param>
/// <param name="DemagFactor">Local static demagnetising factor N along H under the CPW trace (an input, not fitted).</param>
/// <param name="FrequencyGHz">Microwave frequency f (GHz).</param>
/// <param name="WallCoupling">
/// Config A only: the wall-coupling factor κ (0…1; 0 = no mode splitting) of the domain state, whose absorption is
/// then added to the saturated one (see <see cref="BulkCpwModel"/>); null for the saturated absorption alone. Ignored
/// for B.
/// </param>
/// <param name="DomainWeight">Factor on the domain-state absorption (1 = as the saturated one); used with a wall coupling.</param>
/// <param name="DomainDampingFactor">
/// The domain state's damping is this times <paramref name="Damping"/> (1 = the same); used with a wall coupling.
/// </param>
public readonly record struct BulkCpwParameters(
    CpwConfiguration Configuration,
    double AnisotropyFieldKOe,
    double PolarizationKG,
    double GFactor,
    double Damping,
    double DemagFactor,
    double FrequencyGHz,
    double? WallCoupling = null,
    double DomainWeight = 1,
    double DomainDampingFactor = 1)
{
    /// <summary>True if the domain-state absorption is added (config A with a <see cref="WallCoupling"/>).</summary>
    public bool DomainState => Configuration == CpwConfiguration.A && WallCoupling is not null;

    /// <summary>Ω = f / (γ/2π) in kOe.</summary>
    public double OmegaKOe => FrequencyGHz / (BulkCpwModel.GammaPerG * GFactor);
}

/// <summary>
/// Field-swept microwave absorption of a bulk metallic ferromagnet on a CPW (skin-depth surface layer, normal skin
/// effect), with the ferromagnetic resonance (FMR, absorption maximum) and antiresonance (FMAR, absorption minimum
/// at lower field) from one effective permeability. Gaussian units, time dependence exp(+iωt); Gilbert damping enters
/// every stiffness field as H → H + iαΩ.
/// <para>
/// H0 = H − N·J; stiffness fields: config A (H ⊥ c) H_a = H0 − H_K, H_b = H0; config B (H ∥ c) H_a = H_b = H0 + H_K.
/// a = H_a + iαΩ, b = H_b + J + iαΩ, μ_eff = ((a + J)·b − Ω²) / (a·b − Ω²): the denominator vanishes at the FMR,
/// the numerator at the FMAR. Absorption R = Re[e^(−iφ)·√(iμ_eff)] with the root of non-negative real part; φ mixes
/// in the dispersive part (φ = 0: pure absorption; far from resonance R → cos(φ − π/4)).
/// </para>
/// <para>
/// These hold where the sample is saturated, H ≥ <see cref="SaturationField"/>; below it they still give numbers, but
/// not the physics. <see cref="FitRangeStart"/> is the lowest field worth fitting.
/// </para>
/// <para>
/// Config A with a <see cref="BulkCpwParameters.WallCoupling"/> κ adds the absorption of the domain state below
/// H_s = H_K + N·J (a rough model, less certain than the rest) to the saturated one at every field,
/// R = R_sat + w·R_dom (w = <see cref="BulkCpwParameters.DomainWeight"/>), instead of switching between them at H_s.
/// The domain state's damping is c·α (c = <see cref="BulkCpwParameters.DomainDampingFactor"/>), e.g. for a line
/// broadened by the spread of domains. Domain state (<see cref="DomainStatePermeability"/>): with
/// sin ψ = H/H_s, H_a = (H_K + κJ)·cos²ψ, H_b = H_K and only the part p = sin²ψ of the CPW field drives the mode,
/// μ_dom = ((a + pJ)·b − Ω²) / (a·b − Ω²). From H_s up it keeps its value at H_s (ψ = 90°: H_a = 0, H_b = H_K, p = 1),
/// so it adds a constant to R and nothing to dR/dH there.
/// </para>
/// </summary>
public static class BulkCpwModel
{
    /// <summary>γ/2π per unit g (GHz/kOe).</summary>
    public const double GammaPerG = 1.39962;

    /// <summary>Typical values for the 10M Ni-Mn-Ga crystal the model was made for: starting values of a fit.</summary>
    public const double TypicalAnisotropyFieldKOe = 7.2, TypicalPolarizationKG = 6.0, TypicalGFactor = 2.0,
        TypicalDamping = 0.02;

    /// <summary>Local demagnetising factor under the trace for the 8.13 × 2.71 × 2.06 mm crystal, config A (along y).</summary>
    public const double DemagFactorA = 0.282;

    /// <summary>Local demagnetising factor under the trace for the 8.13 × 2.71 × 2.06 mm crystal, config B (along x).</summary>
    public const double DemagFactorB = 0.101;

    /// <summary>The typical demagnetising factor of <paramref name="configuration"/>.</summary>
    public static double DemagFactor(CpwConfiguration configuration) =>
        configuration == CpwConfiguration.A ? DemagFactorA : DemagFactorB;

    /// <summary>μ_eff of the saturated state at field <paramref name="fieldKOe"/> (the wall coupling is ignored).</summary>
    public static Complex EffectivePermeability(double fieldKOe, in BulkCpwParameters p) =>
        Compute(fieldKOe, p, domain: false).Mu;

    /// <summary>
    /// μ_dom of the config A domain state at field <paramref name="fieldKOe"/> (damping c·α), with the value at H_s from
    /// H_s up.
    /// Throws unless <see cref="BulkCpwParameters.DomainState"/>.
    /// </summary>
    public static Complex DomainStatePermeability(double fieldKOe, in BulkCpwParameters p) =>
        p.DomainState
            ? Compute(fieldKOe, p, domain: true).Mu
            : throw new ArgumentException("The domain state needs config A and a wall coupling.", nameof(p));

    /// <summary>
    /// Normalised surface resistance R = Re[e^(−iφ)·√(iμ_eff)], plus <see cref="BulkCpwParameters.DomainWeight"/> times
    /// the same of μ_dom with <see cref="BulkCpwParameters.DomainState"/>; <paramref name="phi"/> in radians.
    /// </summary>
    public static double Absorption(double fieldKOe, in BulkCpwParameters p, double phi = 0)
    {
        var rotation = Complex.FromPolarCoordinates(1, -phi);
        var r = (rotation * Root(Compute(fieldKOe, p, domain: false).Mu)).Real;
        return p.DomainState ? r + p.DomainWeight * (rotation * Root(Compute(fieldKOe, p, domain: true).Mu)).Real : r;
    }

    /// <summary>
    /// dR/dH (per kOe) of <see cref="Absorption"/>, analytic: dμ/dH = (num'·den − num·den')/den² with
    /// num' = (H_a' + p'J)·b + (a + pJ)·H_b' and den' = H_a'·b + a·H_b', and dR/dH = Re[e^(−iφ)·i·dμ/dH / (2√(iμ))].
    /// Saturated, both stiffness fields have slope 1 and p = 1, so num' = (a + J) + b and den' = a + b.
    /// </summary>
    public static double AbsorptionDerivative(double fieldKOe, in BulkCpwParameters p, double phi = 0)
    {
        var rotation = Complex.FromPolarCoordinates(1, -phi);
        var d = Derivative(Compute(fieldKOe, p, domain: false), p.PolarizationKG, rotation);
        return p.DomainState
            ? d + p.DomainWeight * Derivative(Compute(fieldKOe, p, domain: true), p.PolarizationKG, rotation)
            : d;
    }

    private static double Derivative(in State s, double j, Complex rotation)
    {
        var dNum = (s.DHa + s.DP * j) * s.B + (s.A + s.P * j) * s.DHb;
        var dDen = s.DHa * s.B + s.A * s.DHb;
        var dMu = (dNum * s.Den - s.Num * dDen) / (s.Den * s.Den);
        return (rotation * Complex.ImaginaryOne * dMu / (2 * Root(s.Mu))).Real;
    }

    /// <summary>
    /// FMR field (kOe) without damping, where Ω² = H_a(H_b + J). Config A: N·J + ½(H_K − J + √((H_K + J)² + 4Ω²));
    /// config B: N·J − H_K − J/2 + √(J²/4 + Ω²) (valid if H0 ≥ 0).
    /// </summary>
    public static double FmrField(in BulkCpwParameters p)
    {
        var (hk, j, om, nj) = (p.AnisotropyFieldKOe, p.PolarizationKG, p.OmegaKOe, p.DemagFactor * p.PolarizationKG);
        return p.Configuration == CpwConfiguration.A
            ? nj + 0.5 * (hk - j + Math.Sqrt((hk + j) * (hk + j) + 4 * om * om))
            : nj - hk - j / 2 + Math.Sqrt(j * j / 4 + om * om);
    }

    /// <summary>
    /// FMAR field (kOe) without damping, where Ω² = (H_a + J)(H_b + J). Config A: N·J + ½(H_K − 2J + √(H_K² + 4Ω²));
    /// config B: N·J − H_K − J + Ω. Physical only if at least <see cref="SaturationField"/>. With damping the
    /// absorption minimum lies somewhat lower (about 0.1 kOe for α = 0.02).
    /// </summary>
    public static double FmarField(in BulkCpwParameters p)
    {
        var (hk, j, om, nj) = (p.AnisotropyFieldKOe, p.PolarizationKG, p.OmegaKOe, p.DemagFactor * p.PolarizationKG);
        return p.Configuration == CpwConfiguration.A
            ? nj + 0.5 * (hk - 2 * j + Math.Sqrt(hk * hk + 4 * om * om))
            : nj - hk - j + om;
    }

    /// <summary>Lowest field (kOe) of the saturated state: H_K + N·J for config A, N·J for config B.</summary>
    public static double SaturationField(in BulkCpwParameters p) =>
        (p.Configuration == CpwConfiguration.A ? p.AnisotropyFieldKOe : 0) + p.DemagFactor * p.PolarizationKG;

    /// <summary>
    /// Lowest field (kOe) worth fitting: <see cref="SaturationField"/> + 0.3 kOe for config A, + 0.2 kOe for config B;
    /// 0 with the domain state (<see cref="BulkCpwParameters.DomainState"/>), which covers all fields.
    /// </summary>
    public static double FitRangeStart(in BulkCpwParameters p) =>
        p.DomainState ? 0 : SaturationField(p) + (p.Configuration == CpwConfiguration.A ? 0.3 : 0.2);

    /// <summary>
    /// H_K (kOe) that puts the undamped FMR (<see cref="FmrField"/>) at <paramref name="fmrFieldKOe"/>; the H_K of
    /// <paramref name="p"/> is ignored. Config A: with u = 2(H − N·J) + J, H_K = (u² − J² − 4Ω²) / (2(u + J));
    /// config B: H_K = N·J − J/2 + √(J²/4 + Ω²) − H.
    /// </summary>
    public static double AnisotropyFieldForFmr(double fmrFieldKOe, in BulkCpwParameters p)
    {
        var (j, om, nj) = (p.PolarizationKG, p.OmegaKOe, p.DemagFactor * p.PolarizationKG);
        if (p.Configuration == CpwConfiguration.B)
            return nj - j / 2 + Math.Sqrt(j * j / 4 + om * om) - fmrFieldKOe;
        var u = 2 * (fmrFieldKOe - nj) + j;
        return (u * u - j * j - 4 * om * om) / (2 * (u + j));
    }

    /// <summary>
    /// Frequency (GHz) at which the undamped FMR (<see cref="FmrField"/>) lies at <paramref name="fmrFieldKOe"/>;
    /// the frequency of <paramref name="p"/> is ignored. 0 if no frequency does (field too low).
    /// </summary>
    public static double FrequencyForFmr(double fmrFieldKOe, in BulkCpwParameters p)
    {
        var (hk, j, nj) = (p.AnisotropyFieldKOe, p.PolarizationKG, p.DemagFactor * p.PolarizationKG);
        double omegaSquared;
        if (p.Configuration == CpwConfiguration.A)
        {
            var root = 2 * (fmrFieldKOe - nj) - hk + j; // = √((H_K + J)² + 4Ω²)
            omegaSquared = (root * root - (hk + j) * (hk + j)) / 4;
        }
        else
        {
            var root = fmrFieldKOe - nj + hk + j / 2;   // = √(J²/4 + Ω²)
            omegaSquared = root * root - j * j / 4;
        }
        return omegaSquared > 0 ? Math.Sqrt(omegaSquared) * GammaPerG * p.GFactor : 0;
    }

    /// <summary>Uniaxial anisotropy constant K_u (J/m³) = 10⁵ · H_K[kOe] · J[kG] / (8π).</summary>
    public static double AnisotropyConstant(double anisotropyFieldKOe, double polarizationKG) =>
        1e5 * anisotropyFieldKOe * polarizationKG / (8 * Math.PI);

    /// <summary>
    /// μ_eff with its parts, the driven fraction P of the CPW field and the slopes in H of H_a, H_b and P.
    /// </summary>
    private readonly record struct State(
        Complex Mu, Complex Num, Complex Den, Complex A, Complex B, double P, double DHa, double DHb, double DP);

    /// <summary>
    /// The saturated state, or with <paramref name="domain"/> the domain state (with its damping, held at its H_s value
    /// above H_s).
    /// </summary>
    private static State Compute(double fieldKOe, in BulkCpwParameters p, bool domain)
    {
        var om = p.OmegaKOe;
        var j = p.PolarizationKG;
        var hk = p.AnisotropyFieldKOe;
        double ha, hb, driven = 1, dHa = 1, dHb = 1, dDriven = 0;
        if (domain)
        {
            // Domain state: sin ψ = H/H_s, cos²ψ = 1 − sin²ψ; saturated (ψ = ±90°, no slope) from H_s up.
            var hs = SaturationField(p);
            var stiffness = hk + p.WallCoupling!.Value * j;
            var inside = Math.Abs(fieldKOe) < hs;
            var sin = inside ? fieldKOe / hs : Math.Sign(fieldKOe);
            ha = stiffness * (1 - sin * sin);
            hb = hk;
            driven = sin * sin;
            dHa = inside ? -2 * stiffness * sin / hs : 0;
            dHb = 0;
            dDriven = inside ? 2 * sin / hs : 0;
        }
        else
        {
            var h0 = fieldKOe - p.DemagFactor * j;
            (ha, hb) = p.Configuration == CpwConfiguration.A ? (h0 - hk, h0) : (h0 + hk, h0 + hk);
        }
        var damping = new Complex(0, (domain ? p.DomainDampingFactor : 1) * p.Damping * om);
        var a = ha + damping;
        var b = hb + j + damping;
        var num = (a + driven * j) * b - om * om;
        var den = a * b - om * om;
        return new State(num / den, num, den, a, b, driven, dHa, dHb, dDriven);
    }

    /// <summary>√(iμ) on the branch with non-negative real part.</summary>
    private static Complex Root(Complex mu)
    {
        var z = Complex.Sqrt(Complex.ImaginaryOne * mu);
        return z.Real < 0 ? -z : z;
    }
}
