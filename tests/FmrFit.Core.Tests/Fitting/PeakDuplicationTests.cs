using FmrFit.Core.Fitting;

namespace FmrFit.Core.Tests.Fitting;

public class PeakDuplicationTests
{
    private static readonly LorentzianDerivative Lorentzian = new();

    private static double[] Field() => Enumerable.Range(0, 1001).Select(i => 1000 + 20.0 * i).ToArray(); // 1…21 kOe

    public static TheoryData<string> ShapeIds() => new(PeakShapes.All.Select(s => s.Id));

    [Theory]
    [MemberData(nameof(ShapeIds))]
    public void The_two_halves_add_up_to_the_original_for_every_shape(string id)
    {
        var shape = PeakShapes.ById(id)!;
        var field = Field();
        var signal = field.Select(h => Lorentzian.Evaluate(h, [13000, 400, 2e5, 3e4]) + 1e-3 + 1e-7 * h).ToArray();
        var peak = PeakFitter.GuessPeak(shape, field, signal, [], frequencyGHz: 24);

        var halves = PeakDuplication.Duplicate([peak], 0);

        Assert.Equal(2, halves.Count);
        foreach (var h in field)
        {
            var original = peak.Evaluate(h);
            Assert.Equal(original, halves[0].Evaluate(h) + halves[1].Evaluate(h), 1e-12 * Math.Max(1, Math.Abs(original)));
            Assert.Equal(original / 2, halves[0].Evaluate(h), 1e-12 * Math.Max(1, Math.Abs(original)));
        }
    }

    [Fact]
    public void Halves_amplitudes_and_slopes_only()
    {
        var lorentzian = PeakDuplication.Halve(new Peak(Lorentzian, [5000, 200, 3e4, -1e4]));
        var line = PeakDuplication.Halve(new Peak(new LinearBackground(), [0.02, -4e-6]));
        var fmr = PeakShapes.ById("FmrFmarDerivativeADomains")!;
        var domains = PeakDuplication.Halve(new Peak(fmr, [7100, 6000, 2, 0.03, -12, 7.2, 0.282, 24, 0.34, 4.3, 7.1]));

        Assert.Equal([5000, 200, 1.5e4, -0.5e4], lorentzian.Parameters);
        Assert.Equal([0.01, -2e-6], line.Parameters);
        // Only A; the domain-state amplitude factor cA is a ratio and stays.
        Assert.Equal([7100, 6000, 2, 0.03, -12, 3.6, 0.282, 24, 0.34, 4.3, 7.1], domains.Parameters);
    }

    [Fact]
    public void Widens_a_range_the_half_falls_outside_and_keeps_the_rest()
    {
        ParameterRange[] limits = [new(4000, 6000), new(0.1, 500), new(2e4, 1e5), new(-2e4, 2e4)];
        var peak = new Peak(Lorentzian, [5000, 200, 3e4, -1e4], Errors: [1, 2, 3, 4], Limits: limits,
            Fixed: [true, false, false, true], KeepHeight: true, Background: true);

        var half = PeakDuplication.Halve(peak);

        Assert.Equal([limits[0], limits[1], new(1.5e4, 1e5), limits[3]], half.Limits!);
        Assert.Null(half.Errors);
        Assert.Equal(peak.Fixed, half.Fixed);
        Assert.NotSame(peak.Fixed, half.Fixed);
        Assert.True(half.KeepHeight);
        Assert.True(half.Background);
        Assert.Equal([3e4, -1e4], peak.Parameters[2..]); // the original is unchanged
    }

    [Fact]
    public void Duplicate_inserts_the_copy_after_the_peak_and_leaves_the_others()
    {
        var first = new Peak(Lorentzian, [4000, 200, 1e4, 0]);
        var second = new Peak(Lorentzian, [6000, 300, 2e4, 0]);
        var third = new Peak(new LinearBackground(), [0.01, 0]);

        var peaks = PeakDuplication.Duplicate([first, second, third], 1);

        Assert.Equal(4, peaks.Count);
        Assert.Same(first, peaks[0]);
        Assert.Same(third, peaks[3]);
        Assert.Equal([6000, 300, 1e4, 0], peaks[1].Parameters);
        Assert.Equal(peaks[1].Parameters, peaks[2].Parameters);
        Assert.NotSame(peaks[1].Parameters, peaks[2].Parameters);
        Assert.Throws<ArgumentOutOfRangeException>(() => PeakDuplication.Duplicate([first], 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => PeakDuplication.Duplicate([first], -1));
    }
}
