using MathNet.Numerics;

namespace FmrFit.Core.Processing;

/// <summary>
/// Field range around the main resonance: where the signal changes fastest with field.
/// </summary>
/// <param name="Center">Field (Oe) of the largest |d(X,Y)/dH|.</param>
/// <param name="HalfWidth">Half of the field range over which |d(X,Y)/dH| stays above half its maximum (Oe).</param>
public sealed record ResonanceWindow(double Center, double HalfWidth)
{
    /// <summary>
    /// Number of neighbouring points (on each side, in field order, within one branch) used for the local slope fit.
    /// One sweep has half the point density of both sweeps together, so this covers the field range that 10 points of
    /// the interleaved sweeps did.
    /// </summary>
    private const int SlopeHalfSpan = 5;

    /// <summary>Slope fits whose field span is below this fraction of the branch's median span are skipped.</summary>
    private const double MinSpanFraction = 0.5;

    public bool Contains(double field, double widths) => Math.Abs(field - Center) <= widths * HalfWidth;

    /// <summary>Locates the resonance in a single series of points (one branch, see the overload for sweep branches).</summary>
    public static ResonanceWindow? Find(double[] field, double[] x, double[] y) => Find([(field, x, y)]);

    /// <summary>
    /// Locates the resonance. Uses the slope magnitude √((dX/dH)² + (dY/dH)²), which does not depend on the
    /// lock-in phase, from straight-line fits over neighbouring points sorted by field. Each branch (e.g. the up and the
    /// down sweep) is searched on its own, so a drift between the sweeps, which puts points of equal field but different
    /// time and offset next to each other, cannot look like a steep slope. Fits over an unusually short field span (where
    /// the sweep starts, turns or stops) are skipped. The branch with the steepest slope gives the window. Returns null if
    /// no branch has enough points.
    /// </summary>
    public static ResonanceWindow? Find(IReadOnlyList<(double[] Field, double[] X, double[] Y)> branches)
    {
        (ResonanceWindow Window, double Slope)? best = null;
        foreach (var (field, x, y) in branches)
            if (FindInBranch(field, x, y) is { } found && (best is null || found.Slope > best.Value.Slope))
                best = found;
        return best?.Window;
    }

    private static (ResonanceWindow Window, double Slope)? FindInBranch(double[] field, double[] x, double[] y)
    {
        if (field.Length != x.Length || field.Length != y.Length)
            throw new ArgumentException("Field, X and Y must have the same length.");
        if (field.Length < 2 * SlopeHalfSpan + 3)
            return null;

        var order = Enumerable.Range(0, field.Length).OrderBy(i => field[i]).ToArray();
        var h = order.Select(i => field[i]).ToArray();
        var xs = order.Select(i => x[i]).ToArray();
        var ys = order.Select(i => y[i]).ToArray();

        // Where the field hardly moves (start and end of a sweep, where the magnet speeds up or slows down), noise and
        // drift in time divided by a small field step look steep: skip fits over less than half the usual field span.
        var spans = Enumerable.Range(SlopeHalfSpan, h.Length - 2 * SlopeHalfSpan)
            .Select(i => h[i + SlopeHalfSpan] - h[i - SlopeHalfSpan]).Order().ToArray();
        var minSpan = MinSpanFraction * spans[spans.Length / 2];

        var slope = new double[h.Length];
        for (var i = SlopeHalfSpan; i < h.Length - SlopeHalfSpan; i++)
        {
            var range = (i - SlopeHalfSpan)..(i + SlopeHalfSpan + 1);
            var span = h[range.End.Value - 1] - h[range.Start.Value];
            if (span <= 0 || span < minSpan)
                continue;
            var (_, sx) = Fit.Line(h[range], xs[range]);
            var (_, sy) = Fit.Line(h[range], ys[range]);
            slope[i] = Math.Sqrt(sx * sx + sy * sy);
        }

        var peak = Array.IndexOf(slope, slope.Max());
        if (!(slope[peak] > 0))
            return null;

        var lo = peak;
        var hi = peak;
        while (lo > SlopeHalfSpan && slope[lo] > slope[peak] / 2)
            lo--;
        while (hi < h.Length - SlopeHalfSpan - 1 && slope[hi] > slope[peak] / 2)
            hi++;

        var halfWidth = Math.Max((h[hi] - h[lo]) / 2, h[peak + 1] - h[peak - 1]);
        return (new ResonanceWindow(h[peak], halfWidth), slope[peak]);
    }
}
