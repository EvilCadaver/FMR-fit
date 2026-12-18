using FmrFit.Core.Fitting;
using FmrFit.Core.IO;
using FmrFit.Core.Processing;

namespace FmrFit.Core.Tests.Fitting;

public class FmrFmarDerivativeTests
{
    private static readonly FmrFmarDerivative ShapeA = (FmrFmarDerivative)PeakShapes.ById("FmrFmarDerivativeA")!;
    private static readonly FmrFmarDerivative ShapeB = (FmrFmarDerivative)PeakShapes.ById("FmrFmarDerivativeB")!;
    private static readonly FmrFmarDerivative ShapeDomains = (FmrFmarDerivative)PeakShapes.ById("FmrFmarDerivativeADomains")!;

    // [HK (Oe), 4πMs (G), g, α, φ (°), A (mV·Oe), N, f (GHz)]: the reference parameters of the spec at 50 GHz.
    private static double[] Reference(CpwConfiguration c) =>
        [7200, 6000, 2, 0.02, 0, 1000, c == CpwConfiguration.A ? 0.282 : 0.101, 50];

    private static double[] Field(double from, double to, double step) =>
        Enumerable.Range(0, (int)Math.Round((to - from) / step) + 1).Select(i => from + step * i).ToArray();

    /// <summary>The shape's curve plus Gaussian noise of standard deviation <paramref name="noise"/> (fixed seed).</summary>
    private static double[] Synthetic(IPeakShape shape, double[] field, double[] p, double noise)
    {
        var random = new Random(7);
        return field.Select(h =>
        {
            var gauss = Math.Sqrt(-2 * Math.Log(1 - random.NextDouble())) * Math.Cos(2 * Math.PI * random.NextDouble());
            return shape.Evaluate(h, p) + noise * gauss;
        }).ToArray();
    }

    [Fact]
    public void Both_configurations_are_offered_with_their_own_ids()
    {
        Assert.Equal(CpwConfiguration.A, ShapeA.Configuration);
        Assert.Equal(CpwConfiguration.B, ShapeB.Configuration);
        Assert.Equal(3, PeakShapes.All.OfType<FmrFmarDerivative>().Count());
        Assert.Equal(8, ShapeA.ParameterNames.Count);
        Assert.Equal(8, ShapeA.ParameterKinds.Count);
        Assert.Equal(8, ShapeA.DefaultFixed.Count);
    }

    [Theory]
    // H (Oe), dR/dH per kOe at φ = 0 and φ = 30° from the spec's table: with A = 1000 mV·Oe the curve is that in mV.
    [InlineData(CpwConfiguration.A, 21000, 2.83321, 3.03838)]
    [InlineData(CpwConfiguration.A, 17500, 0.05220, -0.17126)]
    [InlineData(CpwConfiguration.B, 8400, 2.09911, 3.58614)]
    [InlineData(CpwConfiguration.B, 9000, -1.83032, -1.38163)]
    public void Evaluates_the_reference_derivative_in_Oe(CpwConfiguration c, double h, double phi0, double phi30)
    {
        var shape = new FmrFmarDerivative(c);
        var p = Reference(c);

        Assert.Equal(phi0, shape.Evaluate(h, p), 1e-4);
        p[4] = 30;
        Assert.Equal(phi30, shape.Evaluate(h, p), 1e-4);
    }

    [Fact]
    public void Is_A_times_the_field_derivative_of_the_absorption()
    {
        var p = Reference(CpwConfiguration.B);
        p[4] = -20;
        p[5] = 3.5;
        var model = ShapeB.ModelParameters(p);
        double R(double oe) => p[5] * BulkCpwModel.Absorption(oe / 1000, model, -20 * Math.PI / 180);

        foreach (var h in new[] { 4000.0, 5270, 8400, 8520, 11000 })
            Assert.Equal((R(h + 0.01) - R(h - 0.01)) / 0.02, ShapeB.Evaluate(h, p), 1e-8);
    }

    [Fact]
    public void Units_of_the_parameters()
    {
        Assert.Equal(["Oe", "G", "1", "1", "°", "mV·Oe", "1", "GHz"], ShapeA.ParameterKinds.Select(ParameterUnits.Of));
        Assert.Equal(["Oe", "G", "1", "1", "deg", "mV*Oe", "1", "GHz"], ShapeA.ParameterKinds.Select(ParameterUnits.Ascii));
        // On derivative data (mV/Oe) A is in mV.
        Assert.Equal("mV", ParameterUnits.OfData(ParameterKind.AmplitudeField, -1));
    }

    [Fact]
    public void Markers_are_the_undamped_FMAR_and_FMR_and_give_the_position()
    {
        var p = Reference(CpwConfiguration.A);
        var model = ShapeA.ModelParameters(p);
        var markers = ShapeA.Markers(p)!.Value;

        Assert.Equal(BulkCpwModel.FmarField(model) * 1000, markers.Left, 1e-9);
        Assert.Equal(BulkCpwModel.FmrField(model) * 1000, markers.Center, 1e-9);
        Assert.Equal(markers.Center, new Peak(ShapeA, p).Position);
        Assert.Equal(-1, Peak.PositionIndex(ShapeA));
        Assert.False(PeakScaling.Applies(ShapeA));
    }

    [Fact]
    public void Sorts_by_its_FMR_among_the_peaks()
    {
        var lorentzian = new LorentzianDerivative();
        Peak[] peaks =
        [
            new(lorentzian, [30000, 200, 1, 0]),
            new(new Core.Fitting.LinearBackground(), [0, 0]),
            new(ShapeA, Reference(CpwConfiguration.A)), // FMR at 21.33 kOe
            new(lorentzian, [5000, 200, 1, 0]),
        ];

        Assert.Equal([3, 2, 0, 1], PeakSorting.Order(peaks));
    }

    [Theory]
    [InlineData(CpwConfiguration.A)]
    [InlineData(CpwConfiguration.B)]
    public void GuessPeak_takes_the_frequency_fixes_the_inputs_and_finds_the_FMR(CpwConfiguration c)
    {
        var shape = new FmrFmarDerivative(c);
        var truth = Reference(c);
        truth[0] = 7600;
        truth[3] = 0.03;
        truth[5] = 20;
        var start = BulkCpwModel.FitRangeStart(shape.ModelParameters(truth)) * 1000;
        var field = Field(start, start + 18000, 10);
        var signal = Synthetic(shape, field, truth, 0);

        var peak = PeakFitter.GuessPeak(shape, field, signal, [], frequencyGHz: 50);

        Assert.Equal(50, peak.Parameters[7]);
        Assert.Equal(shape.DefaultFixed, peak.Fixed);
        Assert.False(peak.Background);
        Assert.True(peak.Parameters[5] > 0, "FMR sign: A > 0");
        // The FMR guessed from the derivative's extrema, so within a fraction of the line width.
        Assert.InRange(peak.Parameters[0], 7400, 7800);
        Assert.All(Enumerable.Range(0, 8), k => Assert.True(peak.Range(k).Contains(peak.Parameters[k])));
        // HK and 4πMs may go down to 0.
        Assert.Equal(new ParameterRange(0, 12000), peak.Range(0));
        Assert.Equal(new ParameterRange(0, 9000), peak.Range(1));
    }

    [Fact]
    public void Guess_without_a_frequency_takes_the_one_that_puts_the_typical_FMR_on_the_largest_feature()
    {
        var p = Reference(CpwConfiguration.B);
        var field = Field(1000, 15000, 10);
        var guess = ShapeB.Guess(field, Synthetic(ShapeB, field, p, 0));

        Assert.InRange(guess[7], 45, 55);
        Assert.Equal(7200, guess[0], 1e-6);
    }

    [Fact]
    public void Round_trip_config_A_recovers_HK_damping_phase_and_amplitude()
    {
        var truth = Reference(CpwConfiguration.A);
        truth[0] = 7350;
        truth[3] = 0.028;
        truth[4] = 12;
        truth[5] = 8;
        var field = Field(10000, 30000, 10);
        var noise = 0.01 * field.Max(h => Math.Abs(ShapeA.Evaluate(h, truth)));
        var signal = Synthetic(ShapeA, field, truth, noise);

        var result = PeakFitter.Fit(field, signal, [PeakFitter.GuessPeak(ShapeA, field, signal, [], frequencyGHz: 50)]);

        var fitted = result.Peaks[0];
        foreach (var k in new[] { 0, 3, 4, 5 })
            Assert.True(Math.Abs(fitted.Parameters[k] - truth[k]) < 4 * fitted.Errors![k],
                $"{ShapeA.ParameterNames[k]}: {fitted.Parameters[k]} ± {fitted.Errors[k]}, true {truth[k]}");
        Assert.Equal(noise, result.StandardDeviation, 0.05 * noise);
    }

    [Fact]
    public void Round_trip_config_B_with_FMR_and_FMAR_also_recovers_the_polarization()
    {
        var truth = Reference(CpwConfiguration.B);
        truth[0] = 6900;
        truth[1] = 6300;
        truth[3] = 0.025;
        truth[4] = -8;
        truth[5] = 5;
        var field = Field(1000, 14000, 10);
        var noise = 0.005 * field.Max(h => Math.Abs(ShapeB.Evaluate(h, truth)));
        var signal = Synthetic(ShapeB, field, truth, noise);

        var start = PeakFitter.GuessPeak(ShapeB, field, signal, [], frequencyGHz: 50).WithFixed(1, false);
        var fitted = PeakFitter.Fit(field, signal, [start]).Peaks[0];

        foreach (var k in new[] { 0, 1, 3, 4, 5 })
            Assert.True(Math.Abs(fitted.Parameters[k] - truth[k]) < 4 * fitted.Errors![k],
                $"{ShapeB.ParameterNames[k]}: {fitted.Parameters[k]} ± {fitted.Errors[k]}, true {truth[k]}");
        Assert.All(new[] { 2, 6, 7 }, k => Assert.Equal(truth[k], fitted.Parameters[k]));
    }

    [Fact]
    public void WithFrequency_sets_f_widening_its_range_and_leaves_other_shapes_alone()
    {
        var peak = new Peak(ShapeA, Reference(CpwConfiguration.A), Errors: new double[8],
            Limits: ShapeA.GuessLimits([], [], Reference(CpwConfiguration.A))).WithFixed(7, true);

        var moved = peak.WithFrequency(150);
        var lorentzian = new Peak(new LorentzianDerivative(), [5000, 200, 1, 0]);

        Assert.Equal(150, moved.Parameters[7]);
        Assert.True(moved.Range(7).Contains(150));
        Assert.True(moved.IsFixed(7));
        Assert.Null(moved.Errors);
        Assert.Same(peak, peak.WithFrequency(50));
        Assert.Same(lorentzian, lorentzian.WithFrequency(150));
    }

    [Theory]
    [InlineData("FmrFmarDerivativeA")]
    [InlineData("FmrFmarDerivativeADomains")]
    [InlineData("FmrFmarDerivativeB")]
    public void Survives_a_fit_file_round_trip(string id)
    {
        var shape = (FmrFmarDerivative)PeakShapes.ById(id)!;
        var p = Reference(shape.Configuration);
        if (shape.DomainState)
            p = [.. p, 0.4, 2, 3];
        var field = Field(1000, 25000, 20);
        var signal = Synthetic(shape, field, p, 0);
        var peak = PeakFitter.GuessPeak(shape, field, signal, [], frequencyGHz: 50);
        var result = PeakFitter.Evaluate(field, signal, [peak]);

        var file = FitFileConversion.ToFitFile("x.csv", [peak], result, DateTimeOffset.Now, data: SignalView.Signal);
        var back = FitFileConversion.ToPeaks(file)[0];

        Assert.Same(shape, back.Shape);
        Assert.Equal(peak.Parameters, back.Parameters);
        Assert.Equal(peak.Fixed, back.Fixed);
        string[] units = ["Oe", "G", "1", "1", "deg", "mV*Oe", "1", "GHz"];
        Assert.Equal(shape.DomainState ? [.. units, "1", "1", "1"] : units, file.Peaks[0].Parameters.Select(x => x.Unit));
    }

    // ---- Config A below and above saturation ----

    [Fact]
    public void Domain_state_shape_is_config_A_with_free_wall_coupling_amplitude_and_damping_factors()
    {
        Assert.True(ShapeDomains.DomainState);
        Assert.Equal(CpwConfiguration.A, ShapeDomains.Configuration);
        Assert.Equal([.. ShapeA.ParameterNames, "κ", "cA", "cα"], ShapeDomains.ParameterNames);
        Assert.Equal([.. ShapeA.ParameterKinds, .. Enumerable.Repeat(ParameterKind.Dimensionless, 3)], ShapeDomains.ParameterKinds);
        Assert.Equal([.. ShapeA.DefaultFixed, false, false, false], ShapeDomains.DefaultFixed);
        Assert.False(ShapeA.DomainState);
        Assert.Throws<ArgumentException>(() => new FmrFmarDerivative(CpwConfiguration.B, domainState: true));
    }

    [Fact]
    public void Domain_state_shape_equals_config_A_above_saturation_and_differs_below()
    {
        var a = Reference(CpwConfiguration.A);
        double[] domains = [.. a, 0.4, 2, 3];
        var hs = BulkCpwModel.SaturationField(ShapeA.ModelParameters(a)) * 1000;

        foreach (var h in new[] { hs + 1, 12000, 21330, 30000 })
            Assert.Equal(ShapeA.Evaluate(h, a), ShapeDomains.Evaluate(h, domains));
        Assert.NotEqual(ShapeA.Evaluate(hs - 2000, a), ShapeDomains.Evaluate(hs - 2000, domains));
    }

    [Fact]
    public void Domain_state_shape_marks_the_saturation_field()
    {
        double[] p = [.. Reference(CpwConfiguration.A), 0.4, 1, 1];
        var markers = ShapeDomains.Markers(p)!.Value;

        Assert.Equal((7.2 + 0.282 * 6) * 1000, markers.Right, 1e-9);
        Assert.Equal(ShapeA.Markers(Reference(CpwConfiguration.A))!.Value.Center, markers.Center);
    }

    [Fact]
    public void Domain_state_shape_passes_wall_coupling_amplitude_and_damping_factors_to_the_model()
    {
        double[] p = [.. Reference(CpwConfiguration.A), 0.4, 2.5, 3];
        var model = ShapeDomains.ModelParameters(p);

        Assert.Equal((0.4, 2.5, 3.0), (model.WallCoupling!.Value, model.DomainWeight, model.DomainDampingFactor));
        // A = 1000 mV·Oe: the curve in mV is dR/dH per kOe.
        Assert.Equal(BulkCpwModel.AbsorptionDerivative(5.5, model), ShapeDomains.Evaluate(5500, p), 1e-12);
    }

    [Fact]
    public void GuessPeak_for_the_domain_state_starts_like_config_A_with_the_typical_wall_coupling()
    {
        var truth = Reference(CpwConfiguration.A);
        var field = Field(1000, 30000, 10);
        var signal = Synthetic(ShapeA, field, truth, 0);

        var a = PeakFitter.GuessPeak(ShapeA, field, signal, [], frequencyGHz: 50);
        var domains = PeakFitter.GuessPeak(ShapeDomains, field, signal, [], frequencyGHz: 50);

        Assert.Equal(a.Parameters, domains.Parameters[..8]);
        Assert.Equal([FmrFmarDerivative.TypicalWallCoupling, 1, 1], domains.Parameters[8..]);
        Assert.Equal(new ParameterRange(0, 1), domains.Range(8));
        Assert.Equal(new ParameterRange(0, 10), domains.Range(9));
        Assert.Equal(new ParameterRange(0.1, 30), domains.Range(10));
    }

    [Fact]
    public void Round_trip_below_and_above_saturation_recovers_the_domain_state_parameters()
    {
        // 24 GHz as the cperpH sample: the broadened domain-state mode lies below H_s, the FMR above.
        double[] truth = [7150, 6000, 2, 0.03, 10, 8, 0.282, 24, 0.3, 3, 5];
        var field = Field(500, 18000, 10);
        var noise = 0.01 * field.Max(h => Math.Abs(ShapeDomains.Evaluate(h, truth)));
        var signal = Synthetic(ShapeDomains, field, truth, noise);

        var result = PeakFitter.Fit(field, signal, [PeakFitter.GuessPeak(ShapeDomains, field, signal, [], frequencyGHz: 24)]);

        var fitted = result.Peaks[0];
        foreach (var k in new[] { 0, 3, 4, 5, 8, 9, 10 })
            Assert.True(Math.Abs(fitted.Parameters[k] - truth[k]) < 4 * fitted.Errors![k],
                $"{ShapeDomains.ParameterNames[k]}: {fitted.Parameters[k]} ± {fitted.Errors[k]}, true {truth[k]}");
    }

    [Fact]
    public void Fits_a_real_measurement_below_and_above_saturation()
    {
        // H ⊥ c at 24 GHz from 1 kOe: the broad domain-state mode at 5–8 kOe and the FMR near 13 kOe. With its own
        // amplitude and damping the domain state follows the data (R² 0.97); the sample is not a perfect crystal.
        var (field, signal, frequency) = UpSweep("MM100610_cperpH_24G.csv", 1000, 16000);
        var peak = PeakFitter.GuessPeak(ShapeDomains, field, signal, [], frequencyGHz: frequency);
        var background = PeakFitter.GuessPeak(new Core.Fitting.LinearBackground(), field, signal, [peak]);

        var result = PeakFitter.Fit(field, signal, [peak, background]);

        var fitted = result.Peaks[0];
        Assert.InRange(fitted.Parameters[0], 6900, 7300);
        Assert.InRange(fitted.Parameters[8], 0.2, 0.5);   // κ ≈ 0.34
        Assert.InRange(fitted.Parameters[9], 2, 8);       // cA ≈ 4.3
        Assert.InRange(fitted.Parameters[10], 3, 12);     // cα ≈ 7.1
        Assert.True(result.RSquared > 0.95, $"R² = {result.RSquared}");
    }

    /// <summary>Up sweep of a real measurement inside [min, max] Oe: field and X in mV.</summary>
    private static (double[] Field, double[] Signal, double FrequencyGHz) UpSweep(string name, double min, double max)
    {
        var m = FmrCsvReader.Read(Path.Combine(AppContext.BaseDirectory, "data", name));
        var up = FieldSweeps.FromMeasurement(m).Up;
        var inside = Enumerable.Range(0, up.Count).Where(i => up.Field[i] >= min && up.Field[i] <= max).ToArray();
        return (inside.Select(i => up.Field[i]).ToArray(), inside.Select(i => up.X[i] * 1000).ToArray(),
            m.Metadata.FrequencyGHz!.Value);
    }

    [Theory]
    // H ⊥ c at 24 GHz: FMR near 13 kOe, saturated above about 8.9 kOe. H ∥ c at 42 GHz: FMR near 4.8 kOe.
    [InlineData("MM100610_cperpH_24G.csv", CpwConfiguration.A, 10000, 16000, 6900, 7300)]
    [InlineData("MM100610_cprllH_42G.csv", CpwConfiguration.B, 1000, 9000, 7900, 8400)]
    public void Fits_a_real_measurement(string name, CpwConfiguration c, double min, double max, double hkMin, double hkMax)
    {
        var shape = new FmrFmarDerivative(c);
        var (field, signal, frequency) = UpSweep(name, min, max);
        var peak = PeakFitter.GuessPeak(shape, field, signal, [], frequencyGHz: frequency);
        var background = PeakFitter.GuessPeak(new Core.Fitting.LinearBackground(), field, signal, [peak]);

        var result = PeakFitter.Fit(field, signal, [peak, background]);

        var fitted = result.Peaks[0];
        Assert.InRange(fitted.Parameters[0], hkMin, hkMax);
        Assert.InRange(fitted.Parameters[3], 0.005, 0.06);
        Assert.True(result.RSquared > 0.98, $"R² = {result.RSquared}");
        Assert.Equal(frequency, fitted.Parameters[7]);
    }
}
