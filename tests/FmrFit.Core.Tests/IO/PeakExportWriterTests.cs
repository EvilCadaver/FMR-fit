using FmrFit.Core.IO;

namespace FmrFit.Core.Tests.IO;

public class PeakExportWriterTests
{
    private static PeakExport Sample(IReadOnlyList<string>? skipped = null, string? sample = "S1_20C") => new(
        ["S1_20C"],
        2,
        skipped ?? [],
        [
            new PeakExportFunction("LorentzianDerivative", "f(H) = lorentz", null, ["xc", "w", "A1", "A2"],
                ["Oe", "Oe", "mV*Oe^2", "mV*Oe^2"]),
            new PeakExportFunction("LinearBackground", "f(H) = c + s*H", null, ["c", "s"], ["mV", "mV/Oe"]),
        ],
        4,
        [
            new PeakExportRow(sample, 46, 19.6036928970045, 19, 1, "LorentzianDerivative", false,
                [9938.200123456, 412.55, 20563.7624240652, -1e-9], [1.5, 2, 438.90730179796014, null], 0.9973123456789, 6.22e-5),
            new PeakExportRow(sample, 46.5, null, null, 2, "LinearBackground", true,
                [0.0012, -3.1e-8], [1e-4, double.NaN], double.NaN, 6.22e-5),
        ]);

    private static string WriteToString(PeakExport export)
    {
        using var writer = new StringWriter();
        PeakExportWriter.Write(writer, export);
        return writer.ToString();
    }

    [Fact]
    public void Header_explains_the_columns_and_maps_numbered_parameters_per_function()
    {
        var lines = WriteToString(Sample()).Split('\n');

        Assert.Equal("# FMR-fit peak export, format 1", lines[0]);
        Assert.Equal("# sample = S1_20C", lines[1]);
        Assert.Equal("# spectra = 2", lines[2]);
        Assert.StartsWith("# missing = --", lines[3]);
        Assert.StartsWith("# columns = sample; f_GHz (frequency); ", lines[4]);
        Assert.Contains("p1..p4 (parameters", lines[4]);
        Assert.Contains("background (1 = marked as background", lines[4]);
        Assert.Equal("# [functions]", lines[5]);
        Assert.Equal("# LorentzianDerivative = f(H) = lorentz", lines[6]);
        Assert.Equal("# LinearBackground = f(H) = c + s*H", lines[7]);
        Assert.Equal("# LorentzianDerivative: p1 = xc (Oe); p2 = w (Oe); p3 = A1 (mV*Oe^2); p4 = A2 (mV*Oe^2)", lines[8]);
        Assert.Equal("# LinearBackground: p1 = c (mV); p2 = s (mV/Oe); p3 = --; p4 = --", lines[9]);
        Assert.Equal("sample,f_GHz,T_avg_C,T_set_C,peak,function,background,p1,p2,p3,p4,e1,e2,e3,e4,r_squared,sigma", lines[10]);
    }

    [Fact]
    public void Rows_use_eight_significant_digits_and_dashes_for_missing_values()
    {
        var lines = WriteToString(Sample()).Split('\n');

        Assert.Equal("S1_20C,46,19.603693,19,1,LorentzianDerivative,0,9938.2001,412.55,20563.762,-1E-09," +
                     "1.5,2,438.9073,--,0.99731235,6.22E-05", lines[11]);
        Assert.Equal("S1_20C,46.5,--,--,2,LinearBackground,1,0.0012,-3.1E-08,--,--,0.0001,--,--,--,--,6.22E-05", lines[12]);
        Assert.Equal("", lines[13]);
    }

    [Fact]
    public void Skipped_files_are_named_only_if_there_are_any()
    {
        Assert.DoesNotContain("# skipped", WriteToString(Sample()));
        Assert.Contains("# skipped = a_30GHz.csv; b_31GHz.csv (no fit with peaks)\n",
            WriteToString(Sample(skipped: ["a_30GHz.csv", "b_31GHz.csv"])));
    }

    [Fact]
    public void Function_variants_are_named_by_their_fitted_column()
    {
        var export = Sample() with
        {
            Functions =
            [
                new PeakExportFunction("LorentzianAbsorption", "f(H) = a", "signal", ["xc"], ["Oe"]),
                new PeakExportFunction("LorentzianAbsorption", "f(H) = a", "integral", ["xc"], ["Oe"]),
            ],
            MaxParameters = 1,
        };

        var text = WriteToString(export);

        Assert.Single(text.Split('\n'), l => l.StartsWith("# LorentzianAbsorption = "));
        Assert.Contains("# LorentzianAbsorption (signal): p1 = xc (Oe)\n", text);
        Assert.Contains("# LorentzianAbsorption (integral): p1 = xc (Oe)\n", text);
    }

    [Fact]
    public void Sample_names_with_commas_are_quoted_and_missing_ones_are_dashes()
    {
        Assert.Contains("\n\"S1, cut \"\"b\"\"\",46,", WriteToString(Sample(sample: "S1, cut \"b\"")));
        Assert.Contains("\n--,46,", WriteToString(Sample(sample: null)));
    }

    [Fact]
    public void Writing_to_disk_leaves_no_temporary_file()
    {
        var folder = Directory.CreateTempSubdirectory("fmrfit-").FullName;
        try
        {
            var path = Path.Combine(folder, "S1_peaks.csv");
            PeakExportWriter.Write(path, Sample());

            Assert.Equal(WriteToString(Sample()), File.ReadAllText(path));
            Assert.Equal([path], Directory.GetFiles(folder));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
