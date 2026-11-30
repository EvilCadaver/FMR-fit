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
    /// Phase change Δ (degrees, in (−90, 90]) that keeps Y as close to 0 as possible over all given points: the least
    /// squares Σ Y'² of the rotated Y, with nothing subtracted, so offsets and backgrounds count as much as the
    /// resonance (for amplitude modulation the large background in X then sets the phase).
    /// Pass the whole measurement (both sweeps). Δ + 180° gives the same result with the sign of X flipped.
    /// </summary>
    /// <remarks>
    /// Σ Y'² = Sxx sin²Δ − 2 Sxy sinΔ cosΔ + Syy cos²Δ (plain sums of products, not centred) is smallest when
    /// (cos Δ, sin Δ) is the major axis of that second-moment matrix, Δ = ½ atan2(2 Sxy, Sxx − Syy).
    /// </remarks>
    public static double EstimateMinY(double[] x, double[] y)
    {
        if (x.Length != y.Length || x.Length == 0)
            throw new ArgumentException("X and Y must have the same, non-zero length.");

        double sxx = 0, syy = 0, sxy = 0;
        for (var i = 0; i < x.Length; i++)
        {
            sxx += x[i] * x[i];
            syy += y[i] * y[i];
            sxy += x[i] * y[i];
        }

        var delta = 0.5 * Math.Atan2(2 * sxy, sxx - syy) * 180 / Math.PI;
        return delta <= -90 ? delta + 180 : delta;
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
