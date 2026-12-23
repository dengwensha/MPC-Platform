using System;
using System.ComponentModel;

namespace MPC.Desktop.ViewModels;

public sealed class MainWindowViewModel : INotifyPropertyChanged
{
    private string _statusText = "No model loaded";

    public string StatusText
    {
        get => _statusText;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (string.Equals(_statusText, value, StringComparison.Ordinal))
            {
                return;
            }

            _statusText = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(StatusText)));
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}
