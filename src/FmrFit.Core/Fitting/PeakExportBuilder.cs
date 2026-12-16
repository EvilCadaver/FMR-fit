using FmrFit.Core.IO;

namespace FmrFit.Core.Fitting;

/// <summary>Collects the saved fits of several work files into one <see cref="PeakExport"/> table.</summary>
public static class PeakExportBuilder
{
    /// <summary>
    /// One row per peak of each entry's fit, entries in the given order and peaks in their fit's order. Sample and
    /// frequency come from the work file's metadata, the temperatures from its summary, values, errors, background
    /// marks and R²/σ from the fit file. Entries without a fit or with a fit without peaks are listed as skipped.
    /// Each line shape is described once per set of units; a shape that appears with different units (fits made on
    /// different columns) gets one description per fitted column.
    /// </summary>
    /// <param name="entries">File name of the work file (for the skipped list), the work file and its fit (null if none).</param>
    public static PeakExport Build(IReadOnlyList<(string Name, WorkFile Work, FitFile? Fit)> entries)
    {
        var rows = new List<PeakExportRow>();
        var skipped = new List<string>();
        var functions = new List<(PeakExportFunction Function, string Data)>();
        var exported = new List<WorkFile>();

        foreach (var (name, work, fit) in entries)
        {
            if (fit is not { Peaks.Count: > 0 })
            {
                skipped.Add(name);
                continue;
            }
            exported.Add(work);
            for (var i = 0; i < fit.Peaks.Count; i++)
            {
                var peak = fit.Peaks[i];
                var units = peak.Parameters.Select(p => p.Unit).ToList();
                if (!functions.Any(f => f.Function.ShapeId == peak.Shape && f.Function.Units.SequenceEqual(units)))
                {
                    var formula = fit.Formulas.FirstOrDefault(f => f.Shape == peak.Shape)?.Formula ?? "";
                    functions.Add((new PeakExportFunction(peak.Shape, formula, null,
                        peak.Parameters.Select(p => p.Name).ToList(), units), fit.Data));
                }
                rows.Add(new PeakExportRow(
                    work.Metadata.SampleName?.Trim(),
                    work.Metadata.FrequencyGHz,
                    work.Temperature?.AverageC,
                    work.Temperature?.SetpointC,
                    i + 1,
                    peak.Shape,
                    peak.Background,
                    peak.Parameters.Select(p => p.Value).ToList(),
                    peak.Parameters.Select(p => p.Error).ToList(),
                    fit.RSquared,
                    fit.StandardDeviationMv));
            }
        }

        // A shape with several unit sets is told apart by the column its fits were made on.
        var described = functions
            .Select(f => functions.Count(g => g.Function.ShapeId == f.Function.ShapeId) > 1
                ? f.Function with { Variant = f.Data }
                : f.Function)
            .ToList();

        var samples = exported
            .Select(f => f.Metadata.SampleName?.Trim())
            .Where(s => !string.IsNullOrEmpty(s))
            .GroupBy(s => s!)
            .OrderByDescending(g => g.Count())
            .ThenBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => g.Key)
            .ToList();

        return new PeakExport(samples, exported.Count, skipped, described,
            described.Count == 0 ? 0 : described.Max(f => f.ParameterNames.Count), rows);
    }
}
