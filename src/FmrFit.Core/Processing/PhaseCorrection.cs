using MathNet.Numerics;
using MathNet.Numerics.LinearRegression;

namespace FmrFit.Core.Processing;

/// <summary>
/// Lock-in phase correction. Changing the reference phase by Δ rotates the outputs:
/// <c>X' = X cos Δ + Y sin Δ</c>, <c>Y' = −X sin Δ + Y cos Δ</c>
/// (what the lock-in would have recorded with its phase set Δ higher).
/// </summary>
public static class PhaseCorrection
{
    /// <summary>Rotates X/Y by <paramref name="deltaDeg"/> degrees.</summary>
    public static (double[] X, double[] Y) Rotate(double[] x, double[] y, double deltaDeg)
    {
        if (x.Length != y.Length)
            throw new ArgumentException("X and Y must have the same length.");

        var (sin, cos) = Math.SinCos(deltaDeg * Math.PI / 180);
        var rx = new double[x.Length];
        var ry = new double[y.Length];
        for (var i = 0; i < x.Length; i++)
        {
            rx[i] = x[i] * cos + y[i] * sin;
            ry[i] = -x[i] * sin + y[i] * cos;
        }
        return (rx, ry);
    }

    /// <summary>
    /// Phase change Δ (degrees, in (−90, 90]) that minimizes the variation of Y after subtracting a linear
    /// background in field from it, i.e. puts as much of the resonance signal as possible into X.
    /// With <paramref name="time"/> the background is linear in field and time (a + b·H + c·t), which also removes a
    /// linear drift of the signal; this needs points whose field and time are not proportional, e.g. both sweeps.
    /// Δ + 180° gives the same result with the sign of X flipped.
    /// The background is used only inside this estimate; the data are not changed.
    /// </summary>
    /// <remarks>
    /// Subtracting the best background from Y' = −X sinΔ + Y cosΔ is a linear operation, so it equals
    /// rotating X and Y after removing their own backgrounds. Then
    /// Var(Y') = Sxx sin²Δ − 2 Sxy sinΔ cosΔ + Syy cos²Δ (covariances of the residuals) is smallest when
    /// (cos Δ, sin Δ) is the major axis of that covariance, Δ = ½ atan2(2 Sxy, Sxx − Syy).
    /// </remarks>
    public static double EstimateMinYVariance(double[] field, double[] x, double[] y, double[]? time = null)
    {
        if (x.Length != y.Length || field.Length != x.Length || x.Length < 3)
            throw new ArgumentException("Field, X and Y must have the same length of at least 3.");
        if (time is not null && (time.Length != field.Length || field.Length < 4))
            throw new ArgumentException("Time must have the length of Field, at least 4.");

        var rx = time is null ? SubtractLine(field, x) : SubtractPlane(field, time, x);
        var ry = time is null ? SubtractLine(field, y) : SubtractPlane(field, time, y);
        double sxx = 0, syy = 0, sxy = 0;
        for (var i = 0; i < rx.Length; i++)
        {
            sxx += rx[i] * rx[i];
            syy += ry[i] * ry[i];
            sxy += rx[i] * ry[i];
        }

        var delta = 0.5 * Math.Atan2(2 * sxy, sxx - syy) * 180 / Math.PI;
        return delta <= -90 ? delta + 180 : delta;
    }

    /// <summary>Half-width of the estimation window, in units of <see cref="ResonanceWindow.HalfWidth"/>.</summary>
    public const double ResonanceWindowWidths = 5;

    private const int MinWindowPoints = 20;

    /// <summary>Points each sweep needs inside the window for the background to include a drift in time.</summary>
    private const int MinSweepPointsForDrift = 10;

    /// <summary>
    /// Phase estimate at the main resonance, using both sweeps, in this order: apply the sweep field correction
    /// (<see cref="SweepLagCorrection.ApplyFieldCorrection"/>); keep only points within
    /// ±<see cref="ResonanceWindowWidths"/> resonance half-widths of the resonance (<see cref="ResonanceWindow.Find"/>,
    /// searched in each sweep on its own); remove a background linear in the corrected field and in time (a linear drift
    /// of the signal, which offsets the up and down sweeps); minimize the variation of Y
    /// (<see cref="EstimateMinYVariance"/>). The drift term is left out if the window holds fewer than
    /// 10 points of either sweep, since within one sweep field and time are nearly proportional.
    /// The window keeps features away from the resonance (e.g. low-field absorption) from pulling the phase.
    /// Falls back to the whole field range if no resonance window with enough points is found.
    /// </summary>
    public static double EstimateAtResonance(FieldSweeps sweeps, double fieldCorrection)
    {
        var (upField, downField) = SweepLagCorrection.ApplyFieldCorrection(sweeps, fieldCorrection);
        double[] field = [.. upField, .. downField];
        double[] time = [.. sweeps.Up.Time, .. sweeps.Down.Time];
        double[] x = [.. sweeps.Up.X, .. sweeps.Down.X];
        double[] y = [.. sweeps.Up.Y, .. sweeps.Down.Y];
        var upCount = upField.Length;

        var window = ResonanceWindow.Find([(upField, sweeps.Up.X, sweeps.Up.Y), (downField, sweeps.Down.X, sweeps.Down.Y)]);
        if (window is not null)
        {
            var inside = Enumerable.Range(0, field.Length)
                .Where(i => window.Contains(field[i], ResonanceWindowWidths)).ToArray();
            if (inside.Length >= MinWindowPoints)
            {
                var upInside = inside.Count(i => i < upCount);
                var withDrift = Math.Min(upInside, inside.Length - upInside) >= MinSweepPointsForDrift;
                return EstimateMinYVariance(
                    inside.Select(i => field[i]).ToArray(),
                    inside.Select(i => x[i]).ToArray(),
                    inside.Select(i => y[i]).ToArray(),
                    withDrift ? inside.Select(i => time[i]).ToArray() : null);
            }
        }

        var bothSweeps = Math.Min(upCount, field.Length - upCount) >= MinSweepPointsForDrift;
        return EstimateMinYVariance(field, x, y, bothSweeps ? time : null);
    }

    /// <summary>Residuals of <paramref name="values"/> after subtracting their least-squares line in <paramref name="field"/>.</summary>
    private static double[] SubtractLine(double[] field, double[] values)
    {
        var (intercept, slope) = Fit.Line(field, values);
        var result = new double[values.Length];
        for (var i = 0; i < values.Length; i++)
            result[i] = values[i] - (intercept + slope * field[i]);
        return result;
    }

    /// <summary>
    /// Residuals of <paramref name="values"/> after subtracting their least-squares fit a + b·field + c·time
    /// (field and time centred for conditioning).
    /// </summary>
    private static double[] SubtractPlane(double[] field, double[] time, double[] values)
    {
        var h0 = field.Average();
        var t0 = time.Average();
        var predictors = field.Select((h, i) => new[] { h - h0, time[i] - t0 }).ToArray();
        var p = Fit.MultiDim(predictors, values, intercept: true, DirectRegressionMethod.QR);
        var result = new double[values.Length];
        for (var i = 0; i < values.Length; i++)
            result[i] = values[i] - (p[0] + p[1] * predictors[i][0] + p[2] * predictors[i][1]);
        return result;
    }

    /// <summary>Wraps an angle in degrees to (−180, 180].</summary>
    public static double Normalize(double deg)
    {
        var r = deg % 360;
        if (r <= -180) r += 360;
        else if (r > 180) r -= 360;
        return r;
    }
}
