using FmrFit.Core.Fitting;

namespace FmrFit.Core.Tests.Fitting;

public class PeakSortingTests
{
    private static readonly LorentzianDerivative Lorentzian = new();
    private static readonly AsymmetricGaussian Gaussian = new();
    private static readonly LinearBackground Line = new();

    private static Peak At(double xc, bool background = false) => new(Lorentzian, [xc, 200, 1e5, 0], Background: background);

    private static Peak Line_(double offset, bool background) => new(Line, [offset, 0], Background: background);

    [Fact]
    public void Peaks_go_by_position_then_lines_then_background_peaks_by_position()
    {
        Peak[] peaks =
        [
            At(7000),                           // 0
            At(9000, background: true),         // 1
            Line_(1, background: false),        // 2: no position, so background anyway
            new(Gaussian, [4000, 1, 100, 100]), // 3
            At(2000, background: true),         // 4
            Line_(2, background: true),         // 5
            At(5000),                           // 6
        ];

        Assert.Equal([3, 6, 0, 2, 5, 4, 1], PeakSorting.Order(peaks));
        Assert.Equal([3, 6, 0, 2, 5, 4, 1], PeakSorting.Sort(peaks).Select(p => Array.IndexOf(peaks, p)));
    }

    [Fact]
    public void Sorting_keeps_the_order_of_equal_positions_and_of_sorted_lists()
    {
        Peak[] equal = [At(5000), At(4000), At(5000)];
        Assert.Equal([1, 0, 2], PeakSorting.Order(equal));

        Peak[] sorted = [At(1000), At(2000), Line_(0, true), At(500, background: true)];
        Assert.Equal([0, 1, 2, 3], PeakSorting.Order(sorted));
    }

    [Fact]
    public void Position_is_the_first_position_parameter_or_null()
    {
        Assert.Equal(5000, At(5000).Position);
        Assert.Equal(4000, new Peak(Gaussian, [4000, 1, 100, 100]).Position);
        Assert.Null(Line_(1, false).Position);
        Assert.Equal(-1, Peak.PositionIndex(Line));
    }

    [Fact]
    public void Empty_list_sorts_to_nothing()
    {
        Assert.Empty(PeakSorting.Order([]));
    }
}
