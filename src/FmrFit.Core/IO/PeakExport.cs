namespace FmrFit.Core.IO;

/// <summary>
/// The fitted peaks of several work files in one table, one row per peak, with the parameters as a common numbered
/// list p1…pN. Built by <c>PeakExportBuilder</c>, written by <see cref="PeakExportWriter"/>.
/// </summary>
/// <param name="SampleNames">Distinct sample names, most frequent first; empty if none is known.</param>
/// <param name="Spectra">Number of work files whose peaks are in the table.</param>
/// <param name="Skipped">File names of the work files left out because they have no (readable) fit with peaks.</param>
/// <param name="Functions">The line shapes in the table, in order of first use, with what p1…pN mean for each.</param>
/// <param name="MaxParameters">N, the largest parameter count of the functions (columns p1…pN and e1…eN).</param>
/// <param name="Rows">One row per peak: work files in the given order, peaks in their fit's order.</param>
public sealed record PeakExport(
    IReadOnlyList<string> SampleNames,
    int Spectra,
    IReadOnlyList<string> Skipped,
    IReadOnlyList<PeakExportFunction> Functions,
    int MaxParameters,
    IReadOnlyList<PeakExportRow> Rows);

/// <summary>What the numbered parameters of one line shape mean.</summary>
/// <param name="ShapeId">Shape identifier, as in fit files, e.g. "LorentzianDerivative".</param>
/// <param name="Formula">Plain-ASCII formula from the fit file; empty if unknown.</param>
/// <param name="Variant">Fitted column ("signal", "integral", "derivative") when the shape appears with different units
/// in the table, so each unit set gets its own description; null otherwise.</param>
/// <param name="ParameterNames">Name of p1, p2, …</param>
/// <param name="Units">Plain-ASCII unit of p1, p2, …</param>
public sealed record PeakExportFunction(
    string ShapeId,
    string Formula,
    string? Variant,
    IReadOnlyList<string> ParameterNames,
    IReadOnlyList<string> Units);

/// <summary>One fitted peak with the measurement it belongs to; null values are unknown.</summary>
/// <param name="Peak">Number of the peak in its fit, from 1.</param>
/// <param name="Background">Whether the peak is marked as background.</param>
/// <param name="Values">p1, p2, … (fewer than <see cref="PeakExport.MaxParameters"/> for shapes with fewer).</param>
/// <param name="Errors">Standard errors of <paramref name="Values"/>; null if fixed or not fitted.</param>
/// <param name="RSquared">R² of the whole fit; NaN if unknown.</param>
/// <param name="Sigma">σ of the whole fit, in the unit of the fitted column; NaN if unknown.</param>
public sealed record PeakExportRow(
    string? Sample,
    double? FrequencyGHz,
    double? TemperatureAvgC,
    double? TemperatureSetC,
    int Peak,
    string ShapeId,
    bool Background,
    IReadOnlyList<double> Values,
    IReadOnlyList<double?> Errors,
    double RSquared,
    double Sigma);
