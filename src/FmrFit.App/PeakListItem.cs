using System.ComponentModel;

namespace FmrFit.App;

/// <summary>
/// One row of the fitting window's peak list: its text changes live while the peak is adjusted, and its tick box
/// marks the peak as background.
/// </summary>
public sealed class PeakListItem(string text, bool isBackground) : INotifyPropertyChanged
{
    private string _text = text;
    private bool _isBackground = isBackground;

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Raised when the background mark changes (by the user's tick box).</summary>
    public event EventHandler? BackgroundChanged;

    public string Text
    {
        get => _text;
        set
        {
            if (_text == value)
                return;
            _text = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Text)));
        }
    }

    public bool IsBackground
    {
        get => _isBackground;
        set
        {
            if (_isBackground == value)
                return;
            _isBackground = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsBackground)));
            BackgroundChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}
