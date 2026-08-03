using System.Windows;

namespace VTool.App;

public partial class ExpressionNameDialog : Window
{
    private readonly HashSet<string> _existingNames;

    public ExpressionNameDialog(string title, string initialName, IEnumerable<string> existingNames)
    {
        _existingNames = existingNames.ToHashSet(StringComparer.Ordinal);
        InitializeComponent();
        Title = title;
        NameTextBox.Text = initialName;
        Loaded += (_, _) =>
        {
            NameTextBox.Focus();
            NameTextBox.SelectAll();
        };
        ValidateInput();
    }

    public string ExpressionName => NameTextBox.Text.Trim();

    private void OnConfirmClick(object sender, RoutedEventArgs e)
    {
        if (ExpressionName.Length is < 1 or > 30)
        {
            return;
        }

        DialogResult = true;
    }

    private void OnNameTextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e) => ValidateInput();

    private void ValidateInput()
    {
        if (!IsInitialized)
        {
            return;
        }

        var name = ExpressionName;
        var message = name.Length is < 1 or > 30
            ? "表情名を1～30文字で入力してください。"
            : _existingNames.Contains(name) ? "同じ名前の表情があります。" : null;
        ConfirmButton.IsEnabled = message is null;
        ValidationText.Text = message ?? "1～30文字。同じ名前は使用できません。";
        ValidationText.Foreground = new System.Windows.Media.SolidColorBrush(
            message is null
                ? System.Windows.Media.Color.FromRgb(98, 125, 152)
                : System.Windows.Media.Color.FromRgb(197, 48, 48));
    }
}
