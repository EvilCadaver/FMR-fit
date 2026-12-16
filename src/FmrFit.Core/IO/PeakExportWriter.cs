using System.Globalization;
using System.Text;

namespace FmrFit.Core.IO;

/// <summary>
/// Writes a <see cref="PeakExport"/> as CSV: "#" comment lines explaining the columns, then one row per peak.
/// <code>
/// # FMR-fit peak export, format 1
/// # sample = MM100610_cprllH_20C
/// # spectra = 10                               &lt;- work files whose peaks are in the table
/// # skipped = X_30GHz.csv; X_31GHz.csv         &lt;- selected work files without a fit; line only if any
/// # missing = --                               &lt;- unknown value, or a parameter the function does not have
/// # columns = sample; f_GHz (frequency); ...   &lt;- what each column means
/// # [functions]
/// # LorentzianDerivative = f(H) = ...          &lt;- formula of each function used
/// # LorentzianDerivative: p1 = xc (Oe); p2 = w (Oe); p3 = A1 (mV*Oe^2); p4 = A2 (mV*Oe^2)
/// # LinearBackground: p1 = c (mV); p2 = s (mV/Oe); p3 = --; p4 = --
/// sample,f_GHz,T_avg_C,T_set_C,peak,function,background,p1,p2,p3,p4,e1,e2,e3,e4,r_squared,sigma
/// S1,46,19.603693,19,1,LorentzianDerivative,0,9938.2001,412.55,...
/// </code>
/// Numbers use invariant culture and <see cref="SignificantDigits"/> significant digits; a missing value is
/// <see cref="Missing"/> (Origin's missing value). The background column is 1 or 0.
/// </summary>
public static class PeakExportWriter
{
    public const string Signature = "# FMR-fit peak export";
    public const int FormatVersion = 1;
    public const string Extension = ".csv";
    public const string Missing = "--";
    public const int SignificantDigits = 8;

    /// <summary>Suffix of the suggested file name: "[sample]_peaks.csv".</summary>
    public const string NameSuffix = "_peaks";

    private static readonly string NumberFormat = "G" + SignificantDigits;

    /// <summary>Writes through a temporary file, so an existing file is only replaced once the new one is complete.</summary>
    public static void Write(string path, PeakExport export)
    {
        var temp = path + ".tmp";
        try
        {
            using (var writer = new StreamWriter(temp, append: false, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)))
                Write(writer, export);
            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp))
                File.Delete(temp);
        }
    }

    public static void Write(TextWriter writer, PeakExport export)
    {
        var n = export.MaxParameters;
        var separator = WorkFileWriter.ListSeparator;
        writer.NewLine = "\n";
        writer.WriteLine($"{Signature}, format {FormatVersion}");
        writer.WriteLine($"# sample = {WorkFileWriter.Escape(string.Join(separator, export.SampleNames))}");
        writer.WriteLine($"# spectra = {export.Spectra.ToString(CultureInfo.InvariantCulture)}");
        if (export.Skipped.Count > 0)
            writer.WriteLine($"# skipped = {WorkFileWriter.Escape(string.Join(separator, export.Skipped))} (no fit with peaks)");
        writer.WriteLine($"# missing = {Missing} (value unknown, or a parameter the function does not have)");
        writer.WriteLine("# columns = sample; f_GHz (frequency); " +
                         "T_avg_C, T_set_C (mean temperature and setpoint during the measurement); " +
                         "peak (number in its fit); function; " +
                         "background (1 = marked as background in the fitting window, 0 = not); " +
                         $"{Range("p", n)} (parameters of the function, see below); " +
                         $"{Range("e", n)} (their standard errors; {Missing} if fixed or not fitted); " +
                         "r_squared, sigma (goodness of the whole fit over its range; sigma in the unit of the fitted column)");

        writer.WriteLine("# [functions]");
        foreach (var function in export.Functions.DistinctBy(f => f.ShapeId).Where(f => f.Formula.Length > 0))
            writer.WriteLine($"# {function.ShapeId} = {function.Formula.Replace("\r", " ").Replace("\n", " ")}");
        foreach (var function in export.Functions)
        {
            var parts = Enumerable.Range(0, n).Select(k => k < function.ParameterNames.Count
                ? $"p{k + 1} = {function.ParameterNames[k]} ({function.Units[k]})"
                : $"p{k + 1} = {Missing}");
            var name = function.Variant is { } v ? $"{function.ShapeId} ({v})" : function.ShapeId;
            writer.WriteLine($"# {name}: {string.Join(separator, parts)}");
        }

        var header = new List<string> { "sample", "f_GHz", "T_avg_C", "T_set_C", "peak", "function", "background" };
        header.AddRange(Enumerable.Range(1, n).Select(k => $"p{k}"));
        header.AddRange(Enumerable.Range(1, n).Select(k => $"e{k}"));
        header.AddRange(["r_squared", "sigma"]);
        writer.WriteLine(string.Join(',', header));

        foreach (var row in export.Rows)
        {
            var cells = new List<string>
            {
                row.Sample is { Length: > 0 } s ? Cell(s) : Missing,
                Number(row.FrequencyGHz),
                Number(row.TemperatureAvgC),
                Number(row.TemperatureSetC),
                row.Peak.ToString(CultureInfo.InvariantCulture),
                Cell(row.ShapeId),
                row.Background ? "1" : "0",
            };
            cells.AddRange(Enumerable.Range(0, n).Select(k => k < row.Values.Count ? Number(row.Values[k]) : Missing));
            cells.AddRange(Enumerable.Range(0, n).Select(k => k < row.Errors.Count ? Number(row.Errors[k]) : Missing));
            cells.Add(Number(row.RSquared));
            cells.Add(Number(row.Sigma));
            writer.WriteLine(string.Join(',', cells));
        }
    }

    /// <summary>A finite number with <see cref="SignificantDigits"/> significant digits; <see cref="Missing"/> otherwise.</summary>
    public static string Number(double? value) =>
        value is { } v && double.IsFinite(v) ? v.ToString(NumberFormat, CultureInfo.InvariantCulture) : Missing;

    /// <summary>Suggested file name without extension: the most frequent sample name + <see cref="NameSuffix"/>.</summary>
    public static string SuggestName(IEnumerable<WorkFile> workFiles) => ProjectArchive.SuggestName(workFiles) + NameSuffix;

    private static string Range(string prefix, int n) => n <= 1 ? $"{prefix}1" : $"{prefix}1..{prefix}{n}";

    /// <summary>A text cell, quoted CSV-style if it contains a comma, quote or line break.</summary>
    private static string Cell(string text)
    {
        text = text.Replace("\r", " ").Replace("\n", " ");
        return text.Contains(',') || text.Contains('"') ? $"\"{text.Replace("\"", "\"\"")}\"" : text;
    }
}
