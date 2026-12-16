namespace FmrFit.Core.Fitting;

/// <summary>Display order of the peaks of a fit.</summary>
public static class PeakSorting
{
    /// <summary>
    /// The sorted order as indices into <paramref name="peaks"/>: first the peaks by position (lowest field first),
    /// then the background, i.e. peaks marked <see cref="Peak.Background"/> and shapes without a position (lines):
    /// lines first, in their current order, then the others by position. Equal positions keep their current order.
    /// </summary>
    public static int[] Order(IReadOnlyList<Peak> peaks) =>
        Enumerable.Range(0, peaks.Count)
            .OrderBy(i => Group(peaks[i]))
            .ThenBy(i => peaks[i].Position ?? 0)
            .ToArray();

    /// <summary>The peaks in <see cref="Order"/>.</summary>
    public static Peak[] Sort(IReadOnlyList<Peak> peaks) => Order(peaks).Select(i => peaks[i]).ToArray();

    /// <summary>0: peak; 1: background line; 2: background peak.</summary>
    private static int Group(Peak peak) => peak.Position is null ? 1 : peak.Background ? 2 : 0;
}
