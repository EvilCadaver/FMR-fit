using FmrFit.Core.Fitting;
using FmrFit.Core.IO;
using FmrFit.Core.Processing;

namespace FmrFit.Core.Tests.Fitting;

public class PeakExportBuilderTests
{
    private static WorkFile Work(string? sample, double frequency, WorkFileTemperature? temperature = null) => new(
        new WorkFileSource(null, DateTimeOffset.MinValue),
        new FmrMetadata(sample, frequency, 10, null, [], null, []),
        null, null,
        new WorkFileProcessing(5, 0, 0, 0, 0, "up&down", 0, 0, 0, 0, 0, 0, 0, null, null),
        [], [],
        Temperature: temperature);

    private static FitFileParameter P(string name, double value, double? error, string unit) =>
        new(name, value, error, unit, double.NegativeInfinity, double.PositiveInfinity, false);

    private static FitFilePeak Lorentzian(double xc, string amplitudeUnit = "mV*Oe^2") => new("LorentzianDerivative", true,
    [
        P("xc", xc, 1.5, "Oe"), P("w", 200, 2, "Oe"), P("A1", 3e4, 100, amplitudeUnit), P("A2", -1e3, null, amplitudeUnit),
    ]);

    private static FitFilePeak Line() => new("LinearBackground", false,
        [P("c", 0.01, 1e-4, "mV"), P("s", -2e-8, 1e-9, "mV/Oe")], Background: true);

    private static FitFile Fit(string data, params FitFilePeak[] peaks) => new(
        "x.csv", 1, 0.01, 0.995, 0.1, 100, 6, 10, "Converged", DateTimeOffset.MinValue,
        peaks.Select(p => p.Shape).Distinct().Select(s => new FitFileFormula(s, $"f(H) for {s}")).ToList(),
        peaks, Data: data);

    [Fact]
    public void One_row_per_peak_with_measurement_values_and_numbered_parameters()
    {
        var export = PeakExportBuilder.Build(
        [
            ("S1_30GHz.csv", Work("S1", 30, new WorkFileTemperature(19.6, 19.5, 19.7, 19)), Fit("signal", Lorentzian(5000), Line())),
            ("S1_31GHz.csv", Work("S1", 31), null),
            ("S1_32GHz.csv", Work("S1", 32), Fit("signal", Lorentzian(5200))),
        ]);

        Assert.Equal(["S1"], export.SampleNames);
        Assert.Equal(2, export.Spectra);
        Assert.Equal(["S1_31GHz.csv"], export.Skipped);
        Assert.Equal(4, export.MaxParameters);
        Assert.Equal(["LorentzianDerivative", "LinearBackground"], export.Functions.Select(f => f.ShapeId));
        Assert.All(export.Functions, f => Assert.Null(f.Variant));
        Assert.Equal(["c", "s"], export.Functions[1].ParameterNames);
        Assert.Equal("f(H) for LinearBackground", export.Functions[1].Formula);

        Assert.Equal(3, export.Rows.Count);
        var (first, line, other) = (export.Rows[0], export.Rows[1], export.Rows[2]);
        Assert.Equal(("S1", (double?)30, (double?)19.6, (double?)19, 1, false), (first.Sample, first.FrequencyGHz,
            first.TemperatureAvgC, first.TemperatureSetC, first.Peak, first.Background));
        Assert.Equal([5000, 200, 3e4, -1e3], first.Values);
        Assert.Equal([1.5, 2, 100, null], first.Errors);
        Assert.Equal((0.995, 0.1), (first.RSquared, first.Sigma));
        Assert.Equal((2, "LinearBackground", true), (line.Peak, line.ShapeId, line.Background));
        Assert.Equal(2, line.Values.Count);
        Assert.Equal((1, (double?)32), (other.Peak, other.FrequencyGHz));
        Assert.Null(other.TemperatureAvgC);
    }

    [Fact]
    public void A_shape_fitted_on_different_columns_is_described_per_column()
    {
        var export = PeakExportBuilder.Build(
        [
            ("a.csv", Work("S1", 30), Fit("signal", Lorentzian(5000))),
            ("b.csv", Work("S1", 31), Fit("integral", Lorentzian(5100, "mV*Oe^3"))),
            ("c.csv", Work("S1", 32), Fit("signal", Lorentzian(5200), Line())),
        ]);

        Assert.Equal(
            [("LorentzianDerivative", "signal"), ("LorentzianDerivative", "integral"), ("LinearBackground", null)],
            export.Functions.Select(f => (f.ShapeId, f.Variant)));
        Assert.Equal(["Oe", "Oe", "mV*Oe^3", "mV*Oe^3"], export.Functions[1].Units);
    }

    [Fact]
    public void Fits_without_peaks_are_skipped_and_nothing_left_gives_an_empty_table()
    {
        var export = PeakExportBuilder.Build([("a.csv", Work(null, 30), Fit("signal"))]);

        Assert.Equal(0, export.Spectra);
        Assert.Equal(["a.csv"], export.Skipped);
        Assert.Empty(export.Rows);
        Assert.Empty(export.SampleNames);
        Assert.Equal(0, export.MaxParameters);
    }

    [Fact]
    public void Real_measurement_with_temperature_exports_its_fitted_peak()
    {
        var m = FmrCsvReader.Read(Path.Combine(AppContext.BaseDirectory, "data", "MM100610_cprllH_20C_46G.csv"));
        var sweeps = FieldSweeps.FromMeasurement(m);
        var settings = new XProcessingSettings(SweepSelection.UpAndDown,
            new Core.Processing.LinearBackground(0, 0), new Core.Processing.LinearBackground(0, 0),
            XSignalProcessing.GuessGrid(sweeps, 0, SweepSelection.UpAndDown));
        var work = WorkFileFactory.Create("46G.csv", m, sweeps, 0, 96.6, settings, normalizePower: false, DateTimeOffset.Now);
        var shape = new LorentzianDerivative();
        var peak = PeakFitter.GuessPeak(shape, work.FieldOe, work.SignalMv, []);
        var result = PeakFitter.Evaluate(work.FieldOe, work.SignalMv, [peak]);
        var fit = FitFileConversion.ToFitFile("46G.csv", [peak], result, DateTimeOffset.Now);

        var export = PeakExportBuilder.Build([("MM100610_cprllH_20C_46GHz.csv", work, fit)]);

        var row = Assert.Single(export.Rows);
        Assert.Equal("MM100610_cprllH_20C", row.Sample);
        Assert.Equal(46, row.FrequencyGHz);
        Assert.Equal(19.604, row.TemperatureAvgC!.Value, 3);
        Assert.Equal(19, row.TemperatureSetC);
        Assert.Equal(peak.Parameters[0], row.Values[0]);
        Assert.Equal(["xc", "w", "A1", "A2"], export.Functions[0].ParameterNames);
    }
}
