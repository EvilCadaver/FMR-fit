using FmrFit.Core.Fitting;

namespace FmrFit.Core.Tests.Fitting;

/// <summary>Reference values from FMR_FMAR_lineshape_spec.md, section 8 (HK 7.2 kOe, J 6 kG, g 2, α 0.02, 50 GHz).</summary>
public class BulkCpwModelTests
{
    private const double Tolerance = 1e-4;
    private static readonly double Phi30 = Math.PI / 6;

    private static BulkCpwParameters A => new(CpwConfiguration.A, 7.2, 6.0, 2.0, 0.02, 0.282, 50);
    private static BulkCpwParameters B => new(CpwConfiguration.B, 7.2, 6.0, 2.0, 0.02, 0.101, 50);

    private static BulkCpwParameters Of(string config) => config == "A" ? A : B;

    [Theory]
    // config, H (kOe), Re μ, Im μ, R (φ = 0), dR/dH (φ = 0), dR/dH (φ = 30°)
    [InlineData("A", 12.00, +0.63602, -0.01739, 0.57168, -0.01965, -0.02868)]
    [InlineData("A", 16.00, +0.30591, -0.05114, 0.42503, -0.06944, -0.11420)]
    [InlineData("A", 17.50, +0.01271, -0.09791, 0.31357, +0.05220, -0.17126)]
    [InlineData("A", 19.00, -0.63616, -0.25933, 0.68787, +0.34160, +0.15887)]
    [InlineData("A", 21.00, -4.58986, -6.02869, 2.60823, +2.83321, +3.03838)]
    [InlineData("A", 21.33, +0.91410, -11.30715, 3.36535, +0.30345, +2.60705)]
    [InlineData("A", 22.00, +5.76237, -2.52914, 2.10025, -1.41094, -1.22702)]
    [InlineData("A", 25.00, +2.13864, -0.10679, 1.06021, -0.08332, -0.10170)]
    [InlineData("B", 2.00, +0.54937, -0.03033, 0.53877, -0.03475, -0.05282)]
    [InlineData("B", 4.00, +0.30978, -0.06170, 0.43449, -0.07791, -0.13368)]
    [InlineData("B", 5.27, +0.01219, -0.11781, 0.34369, +0.07910, -0.16773)]
    [InlineData("B", 7.00, -1.11040, -0.51431, 0.93221, +0.55779, +0.31560)]
    [InlineData("B", 8.40, -1.84930, -8.82391, 2.98660, +2.09911, +3.58614)]
    [InlineData("B", 8.52, +1.11921, -9.78910, 3.13384, +0.20363, +2.35610)]
    [InlineData("B", 9.00, +5.75136, -3.47288, 2.25737, -1.83032, -1.38163)]
    [InlineData("B", 12.00, +2.05690, -0.10254, 1.03971, -0.08214, -0.09965)]
    public void Matches_the_reference_table(string config, double h, double reMu, double imMu, double r, double drdh,
        double drdh30)
    {
        var p = Of(config);
        var mu = BulkCpwModel.EffectivePermeability(h, p);

        Assert.Equal(reMu, mu.Real, Tolerance);
        Assert.Equal(imMu, mu.Imaginary, Tolerance);
        Assert.Equal(r, BulkCpwModel.Absorption(h, p), Tolerance);
        Assert.Equal(drdh, BulkCpwModel.AbsorptionDerivative(h, p), Tolerance);
        Assert.Equal(drdh30, BulkCpwModel.AbsorptionDerivative(h, p, Phi30), Tolerance);
    }

    [Theory]
    [InlineData("A", 21.345, 3.3677, 17.414, 0.3114)]
    [InlineData("B", 8.531, 3.1350, 5.152, 0.3392)]
    public void Absorption_maximum_and_minimum_are_where_the_reference_puts_them(string config, double hMax,
        double rMax, double hMin, double rMin)
    {
        var p = Of(config);
        var fields = Enumerable.Range(0, 30001).Select(i => 1 + 0.001 * i).ToArray(); // 1…31 kOe in 1 Oe steps
        var saturated = fields.Where(h => h >= BulkCpwModel.SaturationField(p)).ToArray();
        var r = saturated.Select(h => BulkCpwModel.Absorption(h, p)).ToArray();
        var iMax = Array.IndexOf(r, r.Max());
        // The minimum between saturation and the FMR (R also falls towards saturation in config B).
        var below = saturated.Select((h, i) => (h, r: r[i])).Where(x => x.h > BulkCpwModel.FmarField(p) - 1 && x.h < saturated[iMax]);
        var min = below.MinBy(x => x.r);

        Assert.Equal(hMax, saturated[iMax], 0.0015);
        Assert.Equal(rMax, r[iMax], Tolerance);
        Assert.Equal(hMin, min.h, 0.0015);
        Assert.Equal(rMin, min.r, Tolerance);
    }

    [Theory]
    [InlineData("A", 21.33, 17.51)]
    [InlineData("B", 8.52, 5.27)]
    public void Closed_form_line_positions_match_the_reference(string config, double fmr, double fmar)
    {
        Assert.Equal(fmr, BulkCpwModel.FmrField(Of(config)), 0.005);
        Assert.Equal(fmar, BulkCpwModel.FmarField(Of(config)), 0.005);
    }

    [Theory]
    [InlineData("A")]
    [InlineData("B")]
    public void Undamped_FMR_and_FMAR_are_where_denominator_and_numerator_vanish(string config)
    {
        var p = Of(config) with { Damping = 0 };

        // μ diverges at the FMR and is 0 at the FMAR.
        Assert.True(BulkCpwModel.EffectivePermeability(BulkCpwModel.FmrField(p) + 1e-9, p).Magnitude > 1e6);
        Assert.True(BulkCpwModel.EffectivePermeability(BulkCpwModel.FmarField(p), p).Magnitude < 1e-9);
    }

    [Theory]
    [InlineData("A", 0.0)]
    [InlineData("A", 0.7)]
    [InlineData("B", 0.0)]
    [InlineData("B", -0.4)]
    public void Analytic_derivative_matches_a_central_difference(string config, double phi)
    {
        var p = Of(config);
        const double step = 1e-5;
        foreach (var h in new[] { 12.0, 16.0, 17.5, 19.0, 21.0, 21.33, 22.0, 25.0, 2.0, 5.27, 8.4, 8.52, 9.0 })
        {
            var numeric = (BulkCpwModel.Absorption(h + step, p, phi) - BulkCpwModel.Absorption(h - step, p, phi)) / (2 * step);
            Assert.Equal(numeric, BulkCpwModel.AbsorptionDerivative(h, p, phi), 1e-8 * Math.Max(1, Math.Abs(numeric)));
        }
    }

    [Fact]
    public void Absorption_tends_to_cos_of_pi_over_4_far_from_resonance()
    {
        Assert.Equal(0.7182, BulkCpwModel.Absorption(200, A), Tolerance);
        Assert.Equal(Math.Cos(Math.PI / 4), BulkCpwModel.Absorption(1e7, A), 1e-4);
        Assert.Equal(Math.Cos(Phi30 - Math.PI / 4), BulkCpwModel.Absorption(1e7, B, Phi30), 1e-4);
    }

    [Theory]
    [InlineData("A")]
    [InlineData("B")]
    public void Inverse_line_position_formulas_give_back_the_input(string config)
    {
        var p = Of(config);
        var fmr = BulkCpwModel.FmrField(p);

        Assert.Equal(7.2, BulkCpwModel.AnisotropyFieldForFmr(fmr, p with { AnisotropyFieldKOe = 99 }), 1e-9);
        Assert.Equal(50, BulkCpwModel.FrequencyForFmr(fmr, p with { FrequencyGHz = 1 }), 1e-9);
    }

    [Fact]
    public void Saturation_and_fit_range_start_follow_the_configuration()
    {
        Assert.Equal(7.2 + 0.282 * 6, BulkCpwModel.SaturationField(A), 1e-12);
        Assert.Equal(7.2 + 0.282 * 6 + 0.3, BulkCpwModel.FitRangeStart(A), 1e-12);
        Assert.Equal(0.101 * 6, BulkCpwModel.SaturationField(B), 1e-12);
        Assert.Equal(0.101 * 6 + 0.2, BulkCpwModel.FitRangeStart(B), 1e-12);
    }

    [Fact]
    public void Anisotropy_constant_from_HK_and_J()
    {
        // 7.2 kOe × 6 kG: K_u = 1e5 · 43.2 / (8π) ≈ 1.719e5 J/m³.
        Assert.Equal(1.71887e5, BulkCpwModel.AnisotropyConstant(7.2, 6.0), 1.0);
    }
}
