using FmrFit.Core.IO;
using FmrFit.Core.Processing;

namespace FmrFit.Core.Tests.Processing;

public class PhaseCorrectionTests
{
    /// <summary>
    /// Absorption-like dip on a large background, all in X (as amplitude modulation records it); Y is 0.
    /// </summary>
    private static (double[] X, double[] Y) SignalInX()
    {
        const int n = 500;
        var x = new double[n];
        var y = new double[n];
        for (var i = 0; i < n; i++)
        {
            var u = (i - 250) / 20.0;
            x[i] = 35 - 2 / (1 + u * u) + 1e-3 * i;
        }
        return (x, y);
    }

    [Fact]
    public void Rotation_follows_lock_in_convention()
    {
        var (x, y) = PhaseCorrection.Rotate([1.0], [0.0], 90);

        Assert.Equal(0, x[0], 12);
        Assert.Equal(-1, y[0], 12);
    }

    [Fact]
    public void Rotation_keeps_magnitude_and_is_undone_by_opposite_angle()
    {
        var (x0, y0) = SignalInX();
        var (x1, y1) = PhaseCorrection.Rotate(x0, y0, 37);
        var (x2, y2) = PhaseCorrection.Rotate(x1, y1, -37);

        for (var i = 0; i < x0.Length; i++)
        {
            Assert.Equal(Math.Sqrt(x0[i] * x0[i] + y0[i] * y0[i]), Math.Sqrt(x1[i] * x1[i] + y1[i] * y1[i]), 10);
            Assert.Equal(x0[i], x2[i], 10);
            Assert.Equal(y0[i], y2[i], 10);
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(7)]
    [InlineData(-60)]
    [InlineData(89)]
    public void Estimate_undoes_a_known_phase_error_and_leaves_Y_at_zero(double error)
    {
        var (x0, y0) = SignalInX();
        var (x, y) = PhaseCorrection.Rotate(x0, y0, -error);

        var delta = PhaseCorrection.EstimateMinY(x, y);

        Assert.Equal(error, delta, 6);
        var (_, yc) = PhaseCorrection.Rotate(x, y, delta);
        Assert.True(yc.Max(Math.Abs) < 1e-9, "Y should be 0 everywhere after correction");
    }

    [Fact]
    public void Offset_in_Y_is_brought_to_zero_rather_than_left_flat()
    {
        // X: background 35 with a dip; Y: the same background seen 8° off. A flat but offset Y (what minimizing
        // only the variation of Y would accept) is not the goal: Y must be near 0.
        var (x0, _) = SignalInX();
        var (x, y) = PhaseCorrection.Rotate(x0, new double[x0.Length], -8);

        var delta = PhaseCorrection.EstimateMinY(x, y);

        Assert.Equal(8, delta, 6);
        var (_, yc) = PhaseCorrection.Rotate(x, y, delta);
        Assert.True(Math.Abs(yc.Average()) < 1e-9);
    }

    [Fact]
    public void Estimate_is_within_plus_minus_90_degrees()
    {
        var (x0, y0) = SignalInX();
        var (x, y) = PhaseCorrection.Rotate(x0, y0, -150); // phase error of +150°, same axis as −30°

        Assert.Equal(-30, PhaseCorrection.EstimateMinY(x, y), 6);
    }

    [Fact]
    public void Data_are_not_changed()
    {
        var (x, y) = PhaseCorrection.Rotate(SignalInX().X, SignalInX().Y, 20);
        var xCopy = x.ToArray();
        var yCopy = y.ToArray();

        PhaseCorrection.EstimateMinY(x, y);

        Assert.Equal(xCopy, x);
        Assert.Equal(yCopy, y);
    }

    /// <summary>
    /// Phases judged on the sample files: Y stays near 0 over the whole sweep.
    /// 33 GHz: large X background (~35 mV) with Y ≈ −4.8 mV recorded; minimizing only the variation of Y left
    /// Y ≈ −0.57 mV. 45 GHz: Y drifts ≈ −3e-7 V/s. 42 GHz (dP/dH, field modulation): Y flat through the resonance.
    /// </summary>
    [Theory]
    [InlineData("MERV_5.1_16mm_33G.csv", 165.8, 1e-4)]
    [InlineData("MERV_5.1_18mm_45G.csv", 167.9, 5e-5)]
    [InlineData("MERV_5.1_NG_42G.csv", 173.0, 5e-6)]
    [InlineData("MM100610_cprllH_42G.csv", 97.4, 1e-6)]
    public void Sample_file_estimates_keep_Y_near_zero(string name, double expectedPhase, double maxAbsY)
    {
        var m = FmrCsvReader.Read(Path.Combine(AppContext.BaseDirectory, "data", name));

        var delta = PhaseCorrection.EstimateMinY(m.X, m.Y);

        Assert.Equal(expectedPhase, m.Metadata.LockInPhaseDeg!.Value + delta, 0.1);
        var (_, y) = PhaseCorrection.Rotate(m.X, m.Y, delta);
        Assert.True(y.Max(Math.Abs) < maxAbsY, $"max |Y| = {y.Max(Math.Abs)} V");
    }

    [Theory]
    [InlineData(190, -170)]
    [InlineData(-180, 180)]
    [InlineData(540, 180)]
    [InlineData(45, 45)]
    public void Normalize_wraps_to_half_open_range(double input, double expected)
    {
        Assert.Equal(expected, PhaseCorrection.Normalize(input), 12);
    }
}
