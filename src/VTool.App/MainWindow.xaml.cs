using System.ComponentModel;
using System.Windows;
using VTool.App.ViewModels;

namespace VTool.App;

public partial class MainWindow : Window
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

    private readonly FirstRunSetupViewModel _viewModel;

    public MainWindow(FirstRunSetupViewModel viewModel)
    {
        _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        InitializeComponent();
        DataContext = viewModel;
        viewModel.PropertyChanged += OnSetupChanged;
    }

    private void OnSetupChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(_viewModel.CurrentStep) or nameof(_viewModel.HasImage))
        {
            QueueStepFocus();
        }
    }

    private void QueueStepFocus() =>
        Dispatcher.InvokeAsync(() =>
        {
            if (!IsLoaded || _viewModel.HasError)
            {
                return;
            }

            SetupScroll.ScrollToTop();
            FrameworkElement target = _viewModel.IsLegacyImportStep ? ImportLegacy
                : _viewModel.IsMicrophoneStep ? (_viewModel.HasMicrophones ? Microphones : Rescan)
                : _viewModel.HasImage ? NextStep : ChooseImage;
            target.Focus();
            target.BringIntoView();
        }, System.Windows.Threading.DispatcherPriority.Loaded);

    private void OnErrorVisibilityChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is true && sender is FrameworkElement error)
        {
            Dispatcher.InvokeAsync(() =>
            {
                if (!error.IsVisible)
                {
                    return;
                }

                if (_viewModel.IsImageStep)
                {
                    var retry = _viewModel.HasImage ? ReplaceImage : ChooseImage;
                    retry.Focus();
                }

                error.BringIntoView();
            }, System.Windows.Threading.DispatcherPriority.Loaded);
        }
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        await _viewModel.InitializeAsync().ConfigureAwait(true);
        QueueStepFocus();
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        _viewModel.PropertyChanged -= OnSetupChanged;
        _viewModel.Dispose();
    }

    private void OnImageDragOver(object sender, DragEventArgs e)
    {
        e.Effects = HasSingleFile(e.Data) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private async void OnImageDrop(object sender, DragEventArgs e)
    {
        if (!HasSingleFile(e.Data))
        {
            return;
        }

        var files = (string[])e.Data.GetData(DataFormats.FileDrop)!;
        await _viewModel.SelectDroppedImageAsync(files[0]).ConfigureAwait(true);
    }

    private static bool HasSingleFile(IDataObject data)
    {
        if (!data.GetDataPresent(DataFormats.FileDrop))
        {
            return false;
        }

        return data.GetData(DataFormats.FileDrop) is string[] { Length: 1 };
    }
}
