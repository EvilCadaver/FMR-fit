using FmrFit.Core.Fitting;
using FmrFit.Core.IO;
using FmrFit.Core.Processing;

namespace FmrFit.Core.Tests.Fitting;

public class FmrFmarDerivativeTests
{
    private static readonly FmrFmarDerivative ShapeA = (FmrFmarDerivative)PeakShapes.ById("FmrFmarDerivativeA")!;
    private static readonly FmrFmarDerivative ShapeB = (FmrFmarDerivative)PeakShapes.ById("FmrFmarDerivativeB")!;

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
        Assert.Equal(2, PeakShapes.All.OfType<FmrFmarDerivative>().Count());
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

    [Fact]
    public void Survives_a_fit_file_round_trip()
    {
        var p = Reference(CpwConfiguration.B);
        var field = Field(1000, 15000, 20);
        var signal = Synthetic(ShapeB, field, p, 0);
        var peak = PeakFitter.GuessPeak(ShapeB, field, signal, [], frequencyGHz: 50);
        var result = PeakFitter.Evaluate(field, signal, [peak]);

        var file = FitFileConversion.ToFitFile("x.csv", [peak], result, DateTimeOffset.Now, data: SignalView.Signal);
        var back = FitFileConversion.ToPeaks(file)[0];

        Assert.Same(ShapeB, back.Shape);
        Assert.Equal(peak.Parameters, back.Parameters);
        Assert.Equal(peak.Fixed, back.Fixed);
        Assert.Equal(["Oe", "G", "1", "1", "deg", "mV*Oe", "1", "GHz"], file.Peaks[0].Parameters.Select(x => x.Unit));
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
