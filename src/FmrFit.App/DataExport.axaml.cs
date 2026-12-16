using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using FmrFit.Core.Fitting;
using FmrFit.Core.IO;
using FmrFit.Core.Processing;

namespace FmrFit.App;

/// <summary>
/// Export settings: choose work files and write them in one file. Shown modally by the main window; returns the
/// written path, or null if nothing was exported.
/// </summary>
public partial class DataExport : Window
{
    private static readonly FilePickerFileType CsvFiles = new("CSV files") { Patterns = ["*" + MapExportWriter.Extension] };

    private List<ExportFileItem> _items = [];

    /// <summary>Row last reached by the current press-and-drag; -1 when no drag is going on.</summary>
    private int _dragIndex = -1;

    /// <summary>What the current drag does to the rows it passes: the state the pressed row was switched to.</summary>
    private bool _dragSelects;

    public DataExport()
    {
        InitializeComponent();
    }

    /// <summary>The main window's files, in its order; unreadable ones and ones without a frequency are not listed.</summary>
    public IReadOnlyList<WorkFileItem> WorkFiles { get; init; } = [];

    /// <summary>Projects/Current: refused as a target, since a file there would be listed as a work file.</summary>
    public string? WorkFolder { get; init; }

    /// <summary>Start folder of the file dialog when no export folder is remembered.</summary>
    public string? ProjectsFolder { get; init; }

    public SettingsStore? Settings { get; init; }

    /// <summary>Number of spectra in the written file (0 if nothing was exported).</summary>
    public int ExportedCount { get; private set; }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        _items = WorkFiles
            .Where(i => i.File is { Metadata.FrequencyGHz: not null })
            .Select(i => new ExportFileItem(i, i.File!))
            .ToList();
        foreach (var item in _items)
            item.PropertyChanged += (_, _) => UpdateStatus();
        FileList.ItemsSource = _items;
        DecimalsInput.Value = Settings?.Current.ExportDecimals ?? MapExportWriter.DefaultDecimals;
        // All start off on every opening, so no earlier choice changes the exported values unnoticed.
        AlignCheckBox.Content = $"Align: subtract the line through the first and last {AlignmentPoints} points of each spectrum";
        ShiftCheckBox.Content = $"Shift: subtract the mean of the last {AlignmentPoints} points of each spectrum";
        UpdateStatus();
    }

    private int Decimals => (int)Math.Round(DecimalsInput.Value);

    private int AlignmentPoints => Settings?.Current.AlignmentPoints ?? ExportOperations.DefaultAlignmentPoints;

    private ExportOperations Operations =>
        new(AlignCheckBox.IsChecked == true, AlignmentPoints, NormaliseCheckBox.IsChecked == true,
            Shift: ShiftCheckBox.IsChecked == true);

    /// <summary>Align already brings the last points' mean to 0, so Align and Shift exclude each other.</summary>
    private void AlignCheckBox_IsCheckedChanged(object? sender, RoutedEventArgs e)
    {
        if (AlignCheckBox.IsChecked == true)
            ShiftCheckBox.IsChecked = false;
    }

    private void ShiftCheckBox_IsCheckedChanged(object? sender, RoutedEventArgs e)
    {
        if (ShiftCheckBox.IsChecked == true)
            AlignCheckBox.IsChecked = false;
    }

    /// <summary>Keeps the entry a whole number and remembers it in the settings.</summary>
    private void DecimalsInput_ValueCommitted(object? sender, RoutedEventArgs e)
    {
        DecimalsInput.Value = Decimals;
        Settings?.Update(s => s with { ExportDecimals = Decimals });
    }

    /// <summary>True when the fitted peaks are exported instead of the spectra for 3D plots.</summary>
    private bool ExportsPeaks => PeaksFormat.IsChecked == true;

    /// <summary>Rounding, aligning, shifting and normalising apply to the 3D export only.</summary>
    private void Format_IsCheckedChanged(object? sender, RoutedEventArgs e)
    {
        // Raised while the window is still being built, before the named controls are set.
        if (DecimalsPanel is null || PeaksFormat is null || StatusText is null)
            return;
        var map = !ExportsPeaks;
        DecimalsPanel.IsEnabled = AlignCheckBox.IsEnabled = ShiftCheckBox.IsEnabled = NormaliseCheckBox.IsEnabled = map;
        UpdateStatus();
    }

    private static bool HasFit(ExportFileItem item) => File.Exists(ProjectFolder.FitFilePath(item.Path));

    private void UpdateStatus()
    {
        var selected = _items.Count(i => i.IsSelected);
        var skipped = WorkFiles.Count - _items.Count;
        var notListed = skipped > 0 ? $"; {skipped} file(s) unreadable or without frequency not listed" : "";
        SelectAllButton.IsEnabled = _items.Count > 0;
        if (ExportsPeaks)
        {
            var fitted = _items.Count(i => i.IsSelected && HasFit(i));
            StatusText.Text = $"{selected} of {_items.Count} selected, {fitted} with a saved fit" + notListed;
            ExportButton.IsEnabled = fitted > 0;
            return;
        }
        // Each file is exported in the form it displays; one table holds one quantity (e.g. P or dP/dH).
        var mixed = MapExportBuilder.Mismatch(_items.Where(i => i.IsSelected).Select(i => i.File));
        StatusText.Text = mixed ?? $"{selected} of {_items.Count} selected" + notListed;
        ExportButton.IsEnabled = selected > 0 && mixed is null;
    }

    /// <summary>Like Num * in a file manager: deselects all if every file is selected, otherwise selects all.</summary>
    private void SelectAllButton_Click(object? sender, RoutedEventArgs e)
    {
        var select = _items.Any(i => !i.IsSelected);
        foreach (var item in _items)
            item.IsSelected = select;
    }

    private void FileList_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        var properties = e.GetCurrentPoint(FileList).Properties;
        if (!properties.IsLeftButtonPressed && !properties.IsRightButtonPressed)
            return;
        var index = RowAt(e.GetPosition(FileList));
        if (index < 0)
            return;

        _dragSelects = !_items[index].IsSelected;
        _items[index].IsSelected = _dragSelects;
        _dragIndex = index;
        e.Pointer.Capture(FileList);
        e.Handled = true;
    }

    /// <summary>
    /// Applies the drag's state to every row from the last one reached to the one under the pointer, so a fast drag
    /// skips none. Above or below the list it scrolls and takes the first or last visible row.
    /// </summary>
    private void FileList_PointerMoved(object? sender, PointerEventArgs e)
    {
        if (_dragIndex < 0)
            return;

        var y = e.GetPosition(Scroller).Y;
        var height = Scroller.Bounds.Height;
        if (y < 0)
            Scroller.LineUp();
        else if (y >= height)
            Scroller.LineDown();
        var inList = Scroller.TranslatePoint(new Point(0, Math.Clamp(y, 0, Math.Max(0, height - 1))), FileList);
        var index = inList is { } p ? RowAt(p) : -1;
        if (index < 0 || index == _dragIndex)
            return;

        var step = Math.Sign(index - _dragIndex);
        for (var i = _dragIndex + step; i != index + step; i += step)
            _items[i].IsSelected = _dragSelects;
        _dragIndex = index;
    }

    private void FileList_PointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_dragIndex < 0)
            return;
        _dragIndex = -1;
        e.Pointer.Capture(null);
        e.Handled = true;
    }

    private void FileList_PointerCaptureLost(object? sender, PointerCaptureLostEventArgs e) => _dragIndex = -1;

    /// <summary>Index of the row at height <paramref name="point"/>.Y in the list (any x); -1 if none.</summary>
    private int RowAt(Point point)
    {
        for (var i = 0; i < _items.Count; i++)
        {
            if (FileList.ContainerFromIndex(i) is not { } row || row.TranslatePoint(default, FileList) is not { } top)
                continue;
            if (point.Y >= top.Y && point.Y < top.Y + row.Bounds.Height)
                return i;
        }
        return -1;
    }

    private async void ExportButton_Click(object? sender, RoutedEventArgs e)
    {
        var selected = _items.Where(i => i.IsSelected).ToList();
        if (selected.Count == 0)
            return;
        var files = selected.Select(i => i.File).ToList();

        // Built before asking for a file name, so a table that can't be made stops it early.
        string title, suggestedName;
        Action<string> write;
        int count;
        if (ExportsPeaks)
        {
            var peaks = PeakExportBuilder.Build(selected.Select(i => (i.Name, i.File, ReadFit(i.Path))).ToList());
            if (peaks.Spectra == 0)
            {
                StatusText.Text = "Not exported: none of the selected files has a readable fit with peaks.";
                return;
            }
            (title, suggestedName, count) = ("Export fitted peaks", PeakExportWriter.SuggestName(files), peaks.Spectra);
            write = path => PeakExportWriter.Write(path, peaks);
        }
        else
        {
            MapExport map;
            try
            {
                map = MapExportBuilder.Build(files, Operations);
            }
            catch (ArgumentException ex)
            {
                StatusText.Text = $"Not exported: {ex.Message}";
                return;
            }
            (title, suggestedName, count) = ("Export for 3D plots", MapExportWriter.SuggestName(files), files.Count);
            var decimals = Decimals;
            write = path => MapExportWriter.Write(path, map, decimals);
        }

        if (await AskExportPathAsync(title, suggestedName) is not { } target)
            return;
        try
        {
            write(target);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            StatusText.Text = $"Could not export: {ex.Message}";
            return;
        }

        if (Path.GetDirectoryName(target) is { Length: > 0 } folder)
            Settings?.Update(s => s with { ExportFolder = folder });
        ExportedCount = count;
        Close(target);
    }

    /// <summary>The saved fit of the work file at <paramref name="workFilePath"/>; null if there is none or it can't be read.</summary>
    private static FitFile? ReadFit(string workFilePath)
    {
        var path = ProjectFolder.FitFilePath(workFilePath);
        if (!File.Exists(path))
            return null;
        try
        {
            return FitFileReader.Read(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException)
        {
            return null;
        }
    }

    /// <summary>
    /// Asks where to write a CSV, starting in the remembered export folder; adds the extension if missing. Null (with
    /// a message for a refused location) if cancelled, not on this computer, or in Projects/Current.
    /// </summary>
    private async Task<string?> AskExportPathAsync(string title, string suggestedName)
    {
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = title,
            SuggestedFileName = suggestedName,
            DefaultExtension = "csv",
            FileTypeChoices = [CsvFiles],
            SuggestedStartLocation = await StartFolderAsync(),
            ShowOverwritePrompt = true,
        });
        if (file is null)
            return null;

        if (file.TryGetLocalPath() is not { } path)
        {
            StatusText.Text = "Please choose a location on this computer.";
            return null;
        }
        if (!path.EndsWith(MapExportWriter.Extension, StringComparison.OrdinalIgnoreCase))
            path += MapExportWriter.Extension;

        var folder = Path.GetDirectoryName(path);
        if (WorkFolder is not null && folder is not null
            && string.Equals(Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar),
                Path.GetFullPath(WorkFolder).TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase))
        {
            StatusText.Text = "Choose another folder: files in Projects/Current are listed as work files.";
            return null;
        }
        return path;
    }

    private void CancelButton_Click(object? sender, RoutedEventArgs e) => Close(null);

    /// <summary>The remembered export folder, else the Projects folder; null (system default) if neither can be opened.</summary>
    private async Task<IStorageFolder?> StartFolderAsync()
    {
        foreach (var folder in new[] { Settings?.Current.ExportFolder, ProjectsFolder })
        {
            if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
                continue;
            try
            {
                if (await StorageProvider.TryGetFolderFromPathAsync(folder) is { } storage)
                    return storage;
            }
            catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or NotSupportedException)
            {
            }
        }
        return null;
    }
}
