namespace FmrFit.Core.Fitting;

/// <summary>
/// FMR and FMAR of a bulk metallic crystal on a CPW as one curve, for field-modulated (dP/dH) data:
/// <c>f(H) = A · dR/dH</c> with R the absorption of <see cref="BulkCpwModel"/> in <see cref="Configuration"/>
/// (A: H ⊥ c, B: H ∥ c). A background is added as a separate <see cref="LinearBackground"/>.
/// Parameters: [HK (Oe), 4πMs (G), g, α, φ (°), A (data units · Oe), N, f (GHz)]. N and f are inputs: a new peak
/// has them fixed (f from the measurement), and also 4πMs and g, which a single sweep cannot separate from HK.
/// A &gt; 0 for the usual FMR sign (positive lobe on the low-field side). Valid only in the saturated state (see
/// <see cref="BulkCpwModel.FitRangeStart"/>): set the fit range above it.
/// <para>
/// With <see cref="DomainState"/> (config A only) the derivative of the domain-state absorption below saturation
/// H_s = HK + N·4πMs is added to the saturated one at every field (it is 0 from H_s up), so one curve covers fields
/// below and above H_s. Three more parameters, all free: κ (wall coupling, 0…1, starts at 0.5) sets the domain-state
/// stiffness, cA its amplitude (cA·A, starts at 1) and cα its damping (cα·α, starts at 1).
/// </para>
/// </summary>
public sealed class FmrFmarDerivative : IPeakShape
{
    private const int Hk = 0, J = 1, G = 2, Alpha = 3, Phi = 4, Amplitude = 5, N = 6, Frequency = 7, Kappa = 8,
        DomainAmplitude = 9, DomainDamping = 10;

    private const double KOe = 1000; // Oe per kOe (and G per kG)

    /// <summary>Starting wall coupling κ of the domain state.</summary>
    public const double TypicalWallCoupling = 0.5;

    /// <param name="configuration">Field direction relative to c.</param>
    /// <param name="domainState">Model the domain state below saturation as well; config A only.</param>
    public FmrFmarDerivative(CpwConfiguration configuration, bool domainState = false)
    {
        if (domainState && configuration != CpwConfiguration.A)
            throw new ArgumentException("The domain state is modelled for config A only.", nameof(domainState));
        Configuration = configuration;
        DomainState = domainState;
        ParameterNames = ["HK", "4πMs", "g", "α", "φ", "A", "N", "f", .. (domainState ? new[] { "κ", "cA", "cα" } : [])];
        ParameterKinds =
        [
            ParameterKind.Field, ParameterKind.Magnetization, ParameterKind.Dimensionless, ParameterKind.Dimensionless,
            ParameterKind.Angle, ParameterKind.AmplitudeField, ParameterKind.Dimensionless, ParameterKind.Frequency,
            .. (domainState ? Enumerable.Repeat(ParameterKind.Dimensionless, 3) : []),
        ];
        DefaultFixed = [false, true, true, false, false, false, true, true, .. (domainState ? new bool[3] : [])];
    }

    public CpwConfiguration Configuration { get; }

    /// <summary>True if the domain state below saturation is modelled (with the extra parameters κ, cA, cα).</summary>
    public bool DomainState { get; }

    public string Id => DomainState ? "FmrFmarDerivativeADomains"
        : Configuration == CpwConfiguration.A ? "FmrFmarDerivativeA" : "FmrFmarDerivativeB";

    public string Name => DomainState ? "FMR + FMAR derivative, bulk on CPW, H ⊥ c, below and above saturation (config A)"
        : Configuration == CpwConfiguration.A ? "FMR + FMAR derivative, bulk on CPW, H ⊥ c (config A)"
        : "FMR + FMAR derivative, bulk on CPW, H ∥ c (config B)";

    public string Formula =>
        "f(H) = A*dR/dH, R = Re[exp(-i*φ)*sqrt(i*mu)] (root with Re >= 0), mu = ((a + J)*b - W^2)/(a*b - W^2), " +
        "a = Ha + i*α*W, b = Hb + J + i*α*W, J = 4πMs, W = f/(1.39962e-3*g) (Oe, f in GHz), H0 = H - N*J, " +
        (Configuration == CpwConfiguration.A ? "Ha = H0 - HK, Hb = H0" : "Ha = Hb = H0 + HK") +
        (DomainState
            ? "; plus cA times the same with mu = ((a + p*J)*b - W^2)/(a*b - W^2), a = Ha + i*cα*α*W, " +
              "b = Hb + J + i*cα*α*W, Ha = (HK + κ*J)*(1 - p), Hb = HK, p = min((H/Hs)^2, 1), Hs = HK + N*J (domain state)"
            : "");

    public IReadOnlyList<string> ParameterNames { get; }

    public IReadOnlyList<ParameterKind> ParameterKinds { get; }

    /// <summary>4πMs, g, N and f start fixed.</summary>
    public IReadOnlyList<bool> DefaultFixed { get; }

    /// <summary>The model's inputs (kOe, kG) from the shape's parameters (Oe, G).</summary>
    public BulkCpwParameters ModelParameters(ReadOnlySpan<double> p) =>
        DomainState
            ? new(Configuration, p[Hk] / KOe, p[J] / KOe, p[G], p[Alpha], p[N], p[Frequency], p[Kappa],
                p[DomainAmplitude], p[DomainDamping])
            : new(Configuration, p[Hk] / KOe, p[J] / KOe, p[G], p[Alpha], p[N], p[Frequency]);

    public double Evaluate(double field, ReadOnlySpan<double> p) =>
        p[Amplitude] * BulkCpwModel.AbsorptionDerivative(field / KOe, ModelParameters(p), p[Phi] * Math.PI / 180) / KOe;

    /// <summary>
    /// As <see cref="Guess(double[], double[], double?)"/>, with the frequency at which the typical material would
    /// have its FMR at the largest feature.
    /// </summary>
    public double[] Guess(double[] field, double[] residual) => Guess(field, residual, null);

    /// <summary>
    /// The FMR on the residual's largest feature: its field H_c midway between the residual's maximum and minimum,
    /// 4πMs and g typical (<see cref="BulkCpwModel"/>), N typical for the configuration, HK that puts the undamped FMR
    /// at H_c, α = (√3/2)·ΔH_pp/Ω from the field separation ΔH_pp of maximum and minimum (within 10⁻⁴…0.3), φ = 0 and A
    /// the least-squares amplitude over the points from <see cref="BulkCpwModel.FitRangeStart"/> up (all points if
    /// none are), from the saturated region also with <see cref="DomainState"/>; κ = <see cref="TypicalWallCoupling"/>,
    /// cA = cα = 1.
    /// </summary>
    public double[] Guess(double[] field, double[] residual, double? frequencyGHz)
    {
        if (field.Length == 0)
            return Typical(frequencyGHz ?? 0);
        var iMax = 0;
        var iMin = 0;
        for (var i = 1; i < residual.Length; i++)
        {
            if (residual[i] > residual[iMax]) iMax = i;
            if (residual[i] < residual[iMin]) iMin = i;
        }
        var centre = (field[iMax] + field[iMin]) / 2 / KOe;
        var peakToPeak = Math.Max(Math.Abs(field[iMin] - field[iMax]), PeakShapes.MinStep(field)) / KOe;

        var p = Typical(frequencyGHz ?? 0);
        if (frequencyGHz is null)
            p[Frequency] = BulkCpwModel.FrequencyForFmr(centre, ModelParameters(p));
        var hk = BulkCpwModel.AnisotropyFieldForFmr(centre, ModelParameters(p));
        if (double.IsFinite(hk) && hk > 0)
            p[Hk] = hk * KOe;
        var omega = ModelParameters(p).OmegaKOe;
        if (omega > 0)
            p[Alpha] = Math.Clamp(Math.Sqrt(3) / 2 * peakToPeak / omega, 1e-4, 0.3);

        // A from a least-squares projection of the residual on the unit-amplitude curve.
        var start = BulkCpwModel.FitRangeStart(ModelParameters(p) with { WallCoupling = null }) * KOe;
        var any = field.Any(h => h >= start);
        double ru = 0, uu = 0;
        for (var i = 0; i < field.Length; i++)
        {
            if (any && field[i] < start)
                continue;
            var u = Evaluate(field[i], p);
            if (!double.IsFinite(u))
                continue;
            ru += residual[i] * u;
            uu += u * u;
        }
        p[Amplitude] = uu > 0 && ru != 0 ? ru / uu : 1;
        return p;
    }

    /// <summary>
    /// HK 3–12 kOe, 4πMs 3–9 kG, g 1.9–2.3, α 10⁻⁴–0.3, φ ±90°, A ±10 |A|, N 0–1, f 0–2f (at least 100 GHz), each
    /// κ 0–1, cA 0–10, cα 0.1–30, each widened to include the guess.
    /// </summary>
    public ParameterRange[]? GuessLimits(double[] field, double[] residual, double[] p) =>
    [
        Including(3000, 12000, p[Hk]),
        Including(3000, 9000, p[J]),
        Including(1.9, 2.3, p[G]),
        Including(1e-4, 0.3, p[Alpha]),
        Including(-90, 90, p[Phi]),
        PeakLimits.FromLimit(ParameterKind.AmplitudeField, p[Amplitude] != 0 ? 10 * Math.Abs(p[Amplitude]) : 1),
        Including(0, 1, p[N]),
        Including(0, Math.Max(100, 2 * p[Frequency]), p[Frequency]),
        .. (DomainState
            ? new[] { Including(0, 1, p[Kappa]), Including(0, 10, p[DomainAmplitude]), Including(0.1, 30, p[DomainDamping]) }
            : []),
    ];

    /// <summary>
    /// Centre at the undamped FMR, left mark at the undamped FMAR, right mark also at the FMR (the model has no
    /// width parameter to mark); with <see cref="DomainState"/> the right mark is the saturation field H_s instead,
    /// below the FMR.
    /// </summary>
    public PeakMarkers? Markers(ReadOnlySpan<double> p)
    {
        var model = ModelParameters(p);
        var fmr = BulkCpwModel.FmrField(model) * KOe;
        var right = DomainState ? BulkCpwModel.SaturationField(model) * KOe : fmr;
        return new PeakMarkers(BulkCpwModel.FmarField(model) * KOe, fmr, right);
    }

    private double[] Typical(double frequencyGHz) =>
    [
        BulkCpwModel.TypicalAnisotropyFieldKOe * KOe, BulkCpwModel.TypicalPolarizationKG * KOe,
        BulkCpwModel.TypicalGFactor, BulkCpwModel.TypicalDamping, 0, 1,
        BulkCpwModel.DemagFactor(Configuration), frequencyGHz,
        .. (DomainState ? new[] { TypicalWallCoupling, 1, 1 } : []),
    ];

    private static ParameterRange Including(double min, double max, double value) =>
        new(Math.Min(min, value), Math.Max(max, value));
}
