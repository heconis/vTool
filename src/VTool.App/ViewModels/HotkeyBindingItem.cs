using VTool.Core.Models;

namespace VTool.App.ViewModels;

public sealed class HotkeyBindingItem : ObservableObject
{
    public const string SettingsTargetId = "settings";
    private bool _isListening;
    private string? _errorText;

    public HotkeyBindingItem(
        string targetId,
        string name,
        Hotkey? hotkey,
        Func<Hotkey?, string> formatter,
        bool registrationFailed)
    {
        TargetId = targetId;
        Name = name;
        Hotkey = hotkey;
        DisplayText = formatter(hotkey);
        RegistrationFailed = registrationFailed;
    }

    public string TargetId { get; }

    public string Name { get; }

    public Hotkey? Hotkey { get; }

    public string DisplayText { get; }

    public bool IsAssigned => Hotkey is not null;

    public bool RegistrationFailed { get; }

    public bool IsListening
    {
        get => _isListening;
        set
        {
            if (SetProperty(ref _isListening, value))
            {
                OnPropertyChanged(nameof(ShownText));
                OnPropertyChanged(nameof(ActionText));
            }
        }
    }

    public string ShownText => IsListening ? "キーを押してください" : DisplayText;

    public string ActionText => IsListening ? "キャンセル" : IsAssigned ? "変更" : "設定";

    public string? ErrorText
    {
        get => _errorText ?? (RegistrationFailed ? "ほかのアプリで使われている可能性があります" : null);
        set
        {
            if (SetProperty(ref _errorText, value))
            {
                OnPropertyChanged(nameof(HasError));
            }
        }
    }

    public bool HasError => ErrorText is not null;
}
