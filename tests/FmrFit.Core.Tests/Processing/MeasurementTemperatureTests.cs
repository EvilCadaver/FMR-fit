using FmrFit.Core.IO;
using FmrFit.Core.Processing;

namespace FmrFit.Core.Tests.Processing;

public class MeasurementTemperatureTests
{
    private static FmrMeasurement With(double[]? temperature, double[]? setpoint)
    {
        var n = temperature?.Length ?? 0;
        var zeros = new double[n];
        return new FmrMeasurement(FmrMetadata.Empty, Enumerable.Range(0, n).Select(i => (double)i).ToArray(),
            zeros, zeros, zeros, 0, temperature, setpoint);
    }

    [Fact]
    public void Summary_is_mean_first_last_and_first_setpoint()
    {
        var t = MeasurementTemperature.Summarize(With([20, 21, 22, 25], [20, 22, 24, 26]));

        Assert.Equal(new WorkFileTemperature(22, 20, 25, 20), t);
    }

    [Fact]
    public void Without_setpoint_column_the_setpoint_is_unknown()
    {
        Assert.Null(MeasurementTemperature.Summarize(With([20, 22], null))!.SetpointC);
    }

    [Fact]
    public void Without_temperature_column_or_rows_there_is_no_summary()
    {
        Assert.Null(MeasurementTemperature.Summarize(With(null, null)));
        Assert.Null(MeasurementTemperature.Summarize(With([], [])));
    }

    [Fact]
    public void Real_file_is_held_near_19_6_degrees_with_setpoint_19()
    {
        var m = FmrCsvReader.Read(Path.Combine(AppContext.BaseDirectory, "data", "MM100610_cprllH_20C_46G.csv"));

        var t = MeasurementTemperature.Summarize(m)!;

        Assert.Equal(19.604, t.AverageC, 3);
        Assert.Equal(1.959878E+1, t.StartC);
        Assert.Equal(1.960346E+1, t.EndC);
        Assert.Equal(19, t.SetpointC);
        Assert.Null(MeasurementTemperature.Summarize(
            FmrCsvReader.Read(Path.Combine(AppContext.BaseDirectory, "data", "MM100610_cprllH_42G.csv"))));
    }
}
