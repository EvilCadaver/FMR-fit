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
public readonly record struct BulkCpwParameters(
    CpwConfiguration Configuration,
    double AnisotropyFieldKOe,
    double PolarizationKG,
    double GFactor,
    double Damping,
    double DemagFactor,
    double FrequencyGHz)
{
    /// <summary>Ω = f / (γ/2π) in kOe.</summary>
    public double OmegaKOe => FrequencyGHz / (BulkCpwModel.GammaPerG * GFactor);
}

/// <summary>
/// Field-swept microwave absorption of a bulk metallic ferromagnet on a CPW (skin-depth surface layer, normal skin
/// effect), with the ferromagnetic resonance (FMR, absorption maximum) and antiresonance (FMAR, absorption minimum
/// at lower field) from one effective permeability. Saturated state only. Gaussian units, time dependence exp(+iωt);
/// Gilbert damping enters every stiffness field as H → H + iαΩ.
/// <para>
/// H0 = H − N·J; stiffness fields: config A (H ⊥ c) H_a = H0 − H_K, H_b = H0; config B (H ∥ c) H_a = H_b = H0 + H_K.
/// a = H_a + iαΩ, b = H_b + J + iαΩ, μ_eff = ((a + J)·b − Ω²) / (a·b − Ω²): the denominator vanishes at the FMR,
/// the numerator at the FMAR. Absorption R = Re[e^(−iφ)·√(iμ_eff)] with the root of non-negative real part; φ mixes
/// in the dispersive part (φ = 0: pure absorption; far from resonance R → cos(φ − π/4)).
/// </para>
/// <para>
/// Valid only where the sample is saturated, H ≥ <see cref="SaturationField"/>; below it the formulas still give
/// numbers, but not the physics. <see cref="FitRangeStart"/> is the lowest field worth fitting.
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

    /// <summary>μ_eff at field <paramref name="fieldKOe"/>.</summary>
    public static Complex EffectivePermeability(double fieldKOe, in BulkCpwParameters p) => Compute(fieldKOe, p).Mu;

    /// <summary>Normalised surface resistance R = Re[e^(−iφ)·√(iμ_eff)]; <paramref name="phi"/> in radians.</summary>
    public static double Absorption(double fieldKOe, in BulkCpwParameters p, double phi = 0) =>
        (Complex.FromPolarCoordinates(1, -phi) * Root(Compute(fieldKOe, p).Mu)).Real;

    /// <summary>
    /// dR/dH (per kOe), analytic: both stiffness fields have slope 1 in H, so dμ/dH = (num'·den − num·den')/den² with
    /// num' = (a + J) + b, den' = a + b, and dR/dH = Re[e^(−iφ)·i·dμ/dH / (2√(iμ))].
    /// </summary>
    public static double AbsorptionDerivative(double fieldKOe, in BulkCpwParameters p, double phi = 0)
    {
        var s = Compute(fieldKOe, p);
        var dNum = s.A + p.PolarizationKG + s.B;
        var dDen = s.A + s.B;
        var dMu = (dNum * s.Den - s.Num * dDen) / (s.Den * s.Den);
        return (Complex.FromPolarCoordinates(1, -phi) * Complex.ImaginaryOne * dMu / (2 * Root(s.Mu))).Real;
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
    /// Lowest field (kOe) worth fitting: <see cref="SaturationField"/> + 0.3 kOe for config A, + 0.2 kOe for config B.
    /// </summary>
    public static double FitRangeStart(in BulkCpwParameters p) =>
        SaturationField(p) + (p.Configuration == CpwConfiguration.A ? 0.3 : 0.2);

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

    private readonly record struct State(Complex Mu, Complex Num, Complex Den, Complex A, Complex B);

    private static State Compute(double fieldKOe, in BulkCpwParameters p)
    {
        var om = p.OmegaKOe;
        var j = p.PolarizationKG;
        var h0 = fieldKOe - p.DemagFactor * j;
        var (ha, hb) = p.Configuration == CpwConfiguration.A
            ? (h0 - p.AnisotropyFieldKOe, h0)
            : (h0 + p.AnisotropyFieldKOe, h0 + p.AnisotropyFieldKOe);
        var damping = new Complex(0, p.Damping * om);
        var a = ha + damping;
        var b = hb + j + damping;
        var num = (a + j) * b - om * om;
        var den = a * b - om * om;
        return new State(num / den, num, den, a, b);
    }

    /// <summary>√(iμ) on the branch with non-negative real part.</summary>
    private static Complex Root(Complex mu)
    {
        var z = Complex.Sqrt(Complex.ImaginaryOne * mu);
        return z.Real < 0 ? -z : z;
    }
}
