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
    private readonly CharacterOutputViewModel _viewModel;
    private readonly IImageFilePicker _imageFilePicker = new ImageFilePicker();

    public SettingsWindow(CharacterOutputViewModel viewModel)
    {
        _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        InitializeComponent();
        DataContext = viewModel;
        Loaded += OnLoaded;
        _viewModel.PropertyChanged += OnViewModelPropertyChanged;
    }

    protected override void OnClosed(EventArgs e)
    {
        _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        base.OnClosed(e);
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _viewModel.RefreshMicrophones();
        UpdateBackgroundColorSwatch();
        ShowSection(_viewModel.InitialSettingsSection != SettingsSection.BackgroundDisplay);
    }

    private async void OnEasyNavigationClick(object sender, RoutedEventArgs e)
    {
        ShowSection(showEasy: true);
        await _viewModel.SelectSettingsSectionAsync(SettingsSection.Easy).ConfigureAwait(true);
    }

    private async void OnBackgroundNavigationClick(object sender, RoutedEventArgs e)
    {
        ShowSection(showEasy: false);
        await _viewModel.SelectSettingsSectionAsync(SettingsSection.BackgroundDisplay).ConfigureAwait(true);
    }

    private void ShowSection(bool showEasy)
    {
        EasyPanel.Visibility = showEasy ? Visibility.Visible : Visibility.Collapsed;
        BackgroundPanel.Visibility = showEasy ? Visibility.Collapsed : Visibility.Visible;
        EasyNavigation.FontWeight = showEasy ? FontWeights.SemiBold : FontWeights.Normal;
        BackgroundNavigation.FontWeight = showEasy ? FontWeights.Normal : FontWeights.SemiBold;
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
        if (Owner is not null)
        {
            Owner.Show();
            Owner.Activate();
        }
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
        _viewModel.IsTransparentBackground ? Color.FromRgb(221, 227, 232) : ParseMediaColor(_viewModel.BackgroundColor));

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
