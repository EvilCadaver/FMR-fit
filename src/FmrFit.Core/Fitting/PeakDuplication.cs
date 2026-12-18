namespace FmrFit.Core.Fitting;

/// <summary>
/// Splits a peak into two equal halves, e.g. to start fitting two overlapping lines from one: the two together give
/// exactly the original curve.
/// </summary>
public static class PeakDuplication
{
    /// <summary>
    /// True for the parameters every shape is linear in, so halving them halves the curve: amplitudes in any unit and
    /// the slope of a line.
    /// </summary>
    public static bool IsHalved(ParameterKind kind) => kind is ParameterKind.Amplitude or ParameterKind.AmplitudeField
        or ParameterKind.AmplitudeFieldSquared or ParameterKind.Slope;

    /// <summary>
    /// The peak with every <see cref="IsHalved"/> parameter divided by 2, so it gives half the curve. A range the halved
    /// value falls outside of (e.g. a minimum above 0) is widened to include it, so the halves still add up to the
    /// original. Errors are dropped; fixing, height keeping and the background mark are kept.
    /// </summary>
    public static Peak Halve(Peak peak)
    {
        var parameters = (double[])peak.Parameters.Clone();
        var limits = (ParameterRange[])peak.LimitsOrDefault().Clone();
        for (var k = 0; k < parameters.Length; k++)
        {
            if (!IsHalved(peak.Shape.ParameterKinds[k]))
                continue;
            parameters[k] /= 2;
            if (!limits[k].Contains(parameters[k]))
                limits[k] = new ParameterRange(Math.Min(limits[k].Min, parameters[k]), Math.Max(limits[k].Max, parameters[k]));
        }
        return peak with
        {
            Parameters = parameters,
            Errors = null,
            Limits = limits,
            Fixed = (bool[]?)peak.Fixed?.Clone(),
        };
    }

    /// <summary>
    /// <paramref name="peaks"/> with peak <paramref name="index"/> replaced by its <see cref="Halve">half</see> and a
    /// copy of that half inserted right after it (at index + 1); the sum of all peaks is unchanged.
    /// </summary>
    public static List<Peak> Duplicate(IReadOnlyList<Peak> peaks, int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, peaks.Count);
        var half = Halve(peaks[index]);
        var result = peaks.ToList();
        result[index] = half;
        result.Insert(index + 1, Halve(peaks[index]));
        return result;
    }
}
