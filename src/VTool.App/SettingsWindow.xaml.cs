using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using VTool.App.Services;
using VTool.App.ViewModels;
using VTool.Core.Models;

namespace VTool.App;

public partial class SettingsWindow : Window
{
    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        var handle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
        var area = System.Windows.Forms.Screen.FromHandle(handle).WorkingArea;
        var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(this);
        if (Width * dpi.DpiScaleX > area.Width || Height * dpi.DpiScaleY > area.Height)
        {
            WindowState = WindowState.Maximized;
        }
    }

    private readonly CharacterOutputViewModel _viewModel;
    private readonly CharacterOutputWindow _outputWindow;
    private readonly IImageFilePicker _imageFilePicker = new ImageFilePicker();
    private string? _listeningHotkeyTarget;

    public SettingsWindow(CharacterOutputViewModel viewModel, CharacterOutputWindow outputWindow)
    {
        _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        _outputWindow = outputWindow ?? throw new ArgumentNullException(nameof(outputWindow));
        InitializeComponent();
        DataContext = viewModel;
        Loaded += OnLoaded;
        PreviewKeyDown += OnHotkeyPreviewKeyDown;
        Deactivated += OnWindowDeactivated;
        _viewModel.PropertyChanged += OnViewModelPropertyChanged;
    }

    protected override void OnClosed(EventArgs e)
    {
        CancelHotkeyCapture();
        PreviewKeyDown -= OnHotkeyPreviewKeyDown;
        Deactivated -= OnWindowDeactivated;
        _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        base.OnClosed(e);
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _viewModel.RefreshAudioInputs();
        UpdateBackgroundColorSwatch();
        ShowSection(_viewModel.InitialSettingsSection);
    }

    private async void OnEasyNavigationClick(object sender, RoutedEventArgs e)
    {
        ShowSection(SettingsSection.Easy);
        await _viewModel.SelectSettingsSectionAsync(SettingsSection.Easy).ConfigureAwait(true);
    }

    private async void OnExpressionsNavigationClick(object sender, RoutedEventArgs e)
    {
        ShowSection(SettingsSection.Expressions);
        await _viewModel.SelectSettingsSectionAsync(SettingsSection.Expressions).ConfigureAwait(true);
    }

    private async void OnBackgroundNavigationClick(object sender, RoutedEventArgs e)
    {
        ShowSection(SettingsSection.BackgroundDisplay);
        await _viewModel.SelectSettingsSectionAsync(SettingsSection.BackgroundDisplay).ConfigureAwait(true);
    }

    private async void OnAdvancedNavigationClick(object sender, RoutedEventArgs e)
    {
        ShowSection(SettingsSection.Advanced);
        await _viewModel.SelectSettingsSectionAsync(SettingsSection.Advanced).ConfigureAwait(true);
    }

    private async void OnAboutNavigationClick(object sender, RoutedEventArgs e)
    {
        ShowSection(SettingsSection.About);
        await _viewModel.SelectSettingsSectionAsync(SettingsSection.About).ConfigureAwait(true);
    }

    internal void ShowSection(SettingsSection section)
    {
        SectionScroll.ScrollToTop();
        EasyPanel.Visibility = section == SettingsSection.Easy ? Visibility.Visible : Visibility.Collapsed;
        ExpressionsPanel.Visibility = section == SettingsSection.Expressions ? Visibility.Visible : Visibility.Collapsed;
        BackgroundPanel.Visibility = section == SettingsSection.BackgroundDisplay ? Visibility.Visible : Visibility.Collapsed;
        AdvancedPanel.Visibility = section == SettingsSection.Advanced ? Visibility.Visible : Visibility.Collapsed;
        AboutPanel.Visibility = section == SettingsSection.About ? Visibility.Visible : Visibility.Collapsed;
        LivePreviewPanel.Visibility = section == SettingsSection.About ? Visibility.Collapsed : Visibility.Visible;
        AboutBrandPanel.Visibility = section == SettingsSection.About ? Visibility.Visible : Visibility.Collapsed;
        SetNavigationState(EasyNavigation, section == SettingsSection.Easy);
        SetNavigationState(ExpressionsNavigation, section == SettingsSection.Expressions);
        SetNavigationState(BackgroundNavigation, section == SettingsSection.BackgroundDisplay);
        SetNavigationState(AdvancedNavigation, section == SettingsSection.Advanced);
        SetNavigationState(AboutNavigation, section == SettingsSection.About);
    }

    private static void SetNavigationState(System.Windows.Controls.Button button, bool selected)
    {
        button.FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal;
        button.Background = selected
            ? new SolidColorBrush(Color.FromRgb(229, 241, 251))
            : Brushes.Transparent;
        button.Foreground = selected
            ? new SolidColorBrush(Color.FromRgb(8, 127, 209))
            : new SolidColorBrush(Color.FromRgb(32, 37, 42));
    }

    private void OnObsHelpClick(object sender, RoutedEventArgs e) => MessageBox.Show(
        "OBSで［ソース］の＋を押し、［ゲームキャプチャ］または［ウィンドウキャプチャ］から「vTool - キャラクター」を選びます。\n\n背景を透過する場合はゲームキャプチャの［透過を許可］を有効にしてください。",
        "vTool - OBSへの追加方法",
        MessageBoxButton.OK,
        MessageBoxImage.Information);

    private void OnRestartSetupClick(object sender, RoutedEventArgs e)
    {
        var result = MessageBox.Show(
            "画像とマイクを、初回セットアップと同じ手順で設定し直します。\n\n現在の設定は残り、セットアップを完了したときに新しい設定へ切り替わります。",
            "vTool - 初回セットアップをやり直す",
            MessageBoxButton.OKCancel,
            MessageBoxImage.Information,
            MessageBoxResult.Cancel);
        if (result != MessageBoxResult.OK)
        {
            return;
        }

        Close();
        _outputWindow.RequestFirstRunRestart();
    }

    private void OnExpressionMenuClick(object sender, RoutedEventArgs e)
    {
        var menu = new System.Windows.Controls.ContextMenu();
        menu.Items.Add(CreateExpressionMenuItem("名前を変更", OnRenameExpressionClick));
        menu.Items.Add(CreateExpressionMenuItem("前へ移動", OnMoveExpressionUpClick));
        menu.Items.Add(CreateExpressionMenuItem("後ろへ移動", OnMoveExpressionDownClick));
        var deleteItem = CreateExpressionMenuItem("削除", OnDeleteExpressionClick);
        deleteItem.IsEnabled = _viewModel.CanDeleteExpression;
        menu.Items.Add(deleteItem);
        menu.PlacementTarget = sender as UIElement;
        menu.IsOpen = true;
    }

    private static System.Windows.Controls.MenuItem CreateExpressionMenuItem(
        string header,
        RoutedEventHandler handler)
    {
        var item = new System.Windows.Controls.MenuItem { Header = header };
        item.Click += handler;
        return item;
    }

    private async void OnCheckForUpdatesClick(object sender, RoutedEventArgs e) =>
        await _viewModel.Updates.CheckForUpdatesAsync().ConfigureAwait(true);

    private async void OnInstallUpdateClick(object sender, RoutedEventArgs e)
    {
        var result = MessageBox.Show(
            "アップデートするとvToolが再起動します。\n配信中ではないことを確認してください。",
            "vTool - アップデート",
            MessageBoxButton.OKCancel,
            MessageBoxImage.Information,
            MessageBoxResult.Cancel);
        if (result == MessageBoxResult.OK)
        {
            await _viewModel.Updates.DownloadAndApplyUpdateAsync().ConfigureAwait(true);
        }
    }

    private void OnCancelUpdateClick(object sender, RoutedEventArgs e) => _viewModel.Updates.CancelUpdateDownload();

    private async void OnAddExpressionClick(object sender, RoutedEventArgs e)
    {
        var dialog = new ExpressionNameDialog(
            "表情を追加",
            "笑顔",
            _viewModel.Expressions.Select(item => item.Name))
        { Owner = this };
        if (dialog.ShowDialog() == true)
        {
            await _viewModel.AddExpressionAsync(dialog.ExpressionName).ConfigureAwait(true);
        }
    }

    private async void OnRenameExpressionClick(object sender, RoutedEventArgs e)
    {
        var current = _viewModel.SelectedExpression;
        if (current is null)
        {
            return;
        }

        var dialog = new ExpressionNameDialog(
            "表情名を変更",
            current.Name,
            _viewModel.Expressions
                .Where(item => item.ExpressionId != current.ExpressionId)
                .Select(item => item.Name))
        { Owner = this };
        if (dialog.ShowDialog() == true)
        {
            await _viewModel.RenameSelectedExpressionAsync(dialog.ExpressionName).ConfigureAwait(true);
        }
    }

    private async void OnDeleteExpressionClick(object sender, RoutedEventArgs e)
    {
        var current = _viewModel.SelectedExpression;
        if (current is null || !_viewModel.CanDeleteExpression)
        {
            return;
        }

        var result = MessageBox.Show(
            $"表情「{current.Name}」を削除しますか？\n\nこの表情の画像割り当ては削除されますが、元の画像ファイルは削除されません。",
            "vTool - 表情を削除",
            MessageBoxButton.OKCancel,
            MessageBoxImage.Question,
            MessageBoxResult.Cancel);
        if (result == MessageBoxResult.OK)
        {
            await _viewModel.DeleteSelectedExpressionAsync().ConfigureAwait(true);
        }
    }

    private async void OnMoveExpressionUpClick(object sender, RoutedEventArgs e) =>
        await _viewModel.MoveSelectedExpressionAsync(-1).ConfigureAwait(true);

    private async void OnMoveExpressionDownClick(object sender, RoutedEventArgs e) =>
        await _viewModel.MoveSelectedExpressionAsync(1).ConfigureAwait(true);

    private async void OnChooseExpressionImageClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string roleName }
            || !Enum.TryParse<ExpressionImageRole>(roleName, out var role))
        {
            return;
        }

        var path = _imageFilePicker.PickImage();
        if (path is not null)
        {
            await _viewModel.AssignExpressionImageAsync(role, path).ConfigureAwait(true);
        }
    }

    private async void OnClearExpressionImageClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string roleName }
            && Enum.TryParse<ExpressionImageRole>(roleName, out var role))
        {
            await _viewModel.ClearExpressionImageAsync(role).ConfigureAwait(true);
        }
    }

    private async void OnChangeImageClick(object sender, RoutedEventArgs e)
    {
        var path = _imageFilePicker.PickImage();
        if (path is not null)
        {
            await _viewModel.ChangeImageAsync(path).ConfigureAwait(true);
        }
    }

    private void OnWindowDragOver(object sender, DragEventArgs e)
    {
        e.Effects = TryGetDroppedImage(e.Data, out _) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private async void OnWindowDrop(object sender, DragEventArgs e)
    {
        if (TryGetDroppedImage(e.Data, out var path))
        {
            await _viewModel.ChangeImageAsync(path!).ConfigureAwait(true);
        }
    }

    private void OnRefreshMicrophonesClick(object sender, RoutedEventArgs e) => _viewModel.RefreshMicrophones();

    private void OnRefreshAudioInputsClick(object sender, RoutedEventArgs e) => _viewModel.RefreshAudioInputs();

    private async void OnCalibrateThresholdsClick(object sender, RoutedEventArgs e) =>
        await _viewModel.CalibrateThresholdsAsync().ConfigureAwait(true);

    private void OnHotkeyActionClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: HotkeyBindingItem item })
        {
            return;
        }

        if (item.IsListening)
        {
            CancelHotkeyCapture();
            return;
        }

        CancelHotkeyCapture();
        _listeningHotkeyTarget = item.TargetId;
        _viewModel.SetHotkeyListening(item.TargetId, true);
        _outputWindow.SuspendHotkeysForCapture();
        Activate();
        Focus();
    }

    private async void OnClearHotkeyClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: HotkeyBindingItem item })
        {
            return;
        }

        if (string.Equals(_listeningHotkeyTarget, item.TargetId, StringComparison.Ordinal))
        {
            CancelHotkeyCapture();
        }

        await _viewModel.ClearHotkeyAsync(item.TargetId).ConfigureAwait(true);
    }

    private async void OnClearAllHotkeysClick(object sender, RoutedEventArgs e)
    {
        var result = MessageBox.Show(
            "表情切り替えと「設定を開く」のホットキーをすべて解除しますか？\n\n表情や画像は削除されません。設定画面はキャラクター画面のダブルクリックまたはタスクトレイから開けます。",
            "vTool - ホットキーをすべて解除",
            MessageBoxButton.OKCancel,
            MessageBoxImage.Question,
            MessageBoxResult.Cancel);
        if (result != MessageBoxResult.OK)
        {
            return;
        }

        CancelHotkeyCapture();
        await _viewModel.ClearAllHotkeysAsync().ConfigureAwait(true);
    }

    private async void OnHotkeyPreviewKeyDown(object sender, KeyEventArgs e)
    {
        var targetId = _listeningHotkeyTarget;
        if (targetId is null)
        {
            return;
        }

        e.Handled = true;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.Escape)
        {
            CancelHotkeyCapture();
            return;
        }

        if (key is Key.LeftCtrl or Key.RightCtrl
            or Key.LeftAlt or Key.RightAlt
            or Key.LeftShift or Key.RightShift
            or Key.LWin or Key.RWin
            or Key.None)
        {
            return;
        }

        var virtualKey = KeyInterop.VirtualKeyFromKey(key);
        if (virtualKey is <= 0 or > 0xFE)
        {
            _viewModel.SetHotkeyListening(targetId, true, "このキーは登録できません");
            return;
        }

        var modifiers = GetPressedModifiers();
        var hotkey = new Hotkey(modifiers, HotkeyKey.FromVirtualKey((uint)virtualKey));
        if (await _viewModel.AssignHotkeyAsync(targetId, hotkey).ConfigureAwait(true))
        {
            FinishHotkeyCapture();
        }
    }

    private void OnWindowDeactivated(object? sender, EventArgs e)
    {
        if (_listeningHotkeyTarget is not null)
        {
            CancelHotkeyCapture();
        }
    }

    private void CancelHotkeyCapture()
    {
        if (_listeningHotkeyTarget is null)
        {
            return;
        }

        FinishHotkeyCapture();
    }

    private void FinishHotkeyCapture()
    {
        var targetId = _listeningHotkeyTarget;
        _listeningHotkeyTarget = null;
        if (targetId is not null)
        {
            _viewModel.SetHotkeyListening(targetId, false);
        }

        _outputWindow.ResumeHotkeysAfterCapture();
    }

    private static IReadOnlyList<HotkeyModifier> GetPressedModifiers()
    {
        var result = new List<HotkeyModifier>();
        var modifiers = Keyboard.Modifiers;
        if (modifiers.HasFlag(ModifierKeys.Control))
        {
            result.Add(HotkeyModifier.Control);
        }

        if (modifiers.HasFlag(ModifierKeys.Alt))
        {
            result.Add(HotkeyModifier.Alt);
        }

        if (modifiers.HasFlag(ModifierKeys.Shift))
        {
            result.Add(HotkeyModifier.Shift);
        }

        if (modifiers.HasFlag(ModifierKeys.Windows))
        {
            result.Add(HotkeyModifier.Windows);
        }

        return result;
    }

    private void OnChooseColorClick(object sender, RoutedEventArgs e)
    {
        using var dialog = new System.Windows.Forms.ColorDialog
        {
            FullOpen = true,
            AnyColor = true,
            Color = ParseDrawingColor(_viewModel.BackgroundColor),
        };
        if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
        {
            _viewModel.SetBackgroundColor(dialog.Color.R, dialog.Color.G, dialog.Color.B);
        }
    }

    private void OnShowOutputClick(object sender, RoutedEventArgs e)
    {
        _outputWindow.Show();
        _outputWindow.Activate();
    }

    private void OnResetPlacementClick(object sender, RoutedEventArgs e) => _viewModel.ResetAvatarPlacement();

    private async void OnRetrySaveClick(object sender, RoutedEventArgs e) =>
        await _viewModel.RetrySaveAsync().ConfigureAwait(true);

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(CharacterOutputViewModel.BackgroundColor))
        {
            UpdateBackgroundColorSwatch();
        }
        else if (e.PropertyName == nameof(CharacterOutputViewModel.IsTransparentBackground))
        {
            UpdatePreviewBackground();
        }
    }

    private void UpdateBackgroundColorSwatch()
    {
        var color = ParseMediaColor(_viewModel.BackgroundColor);
        BackgroundColorSwatch.Background = new SolidColorBrush(color);
        UpdatePreviewBackground();
    }

    private void UpdatePreviewBackground() => PreviewBorder.Background = new SolidColorBrush(
        _viewModel.IsTransparentBackground ? Color.FromRgb(238, 248, 254) : ParseMediaColor(_viewModel.BackgroundColor));

    private static bool TryGetDroppedImage(IDataObject data, out string? path)
    {
        path = null;
        if (!data.GetDataPresent(DataFormats.FileDrop)
            || data.GetData(DataFormats.FileDrop) is not string[] { Length: 1 } files)
        {
            return false;
        }

        var extension = Path.GetExtension(files[0]);
        if (!new[] { ".png", ".jpg", ".jpeg", ".gif" }.Contains(extension, StringComparer.OrdinalIgnoreCase))
        {
            return false;
        }

        path = files[0];
        return true;
    }

    private static Color ParseMediaColor(string value) => Color.FromRgb(
        Convert.ToByte(value.Substring(1, 2), 16),
        Convert.ToByte(value.Substring(3, 2), 16),
        Convert.ToByte(value.Substring(5, 2), 16));

    private static System.Drawing.Color ParseDrawingColor(string value) => System.Drawing.Color.FromArgb(
        Convert.ToByte(value.Substring(1, 2), 16),
        Convert.ToByte(value.Substring(3, 2), 16),
        Convert.ToByte(value.Substring(5, 2), 16));
}
