using System.ComponentModel;
using System.Windows;
using VTool.App.ViewModels;

namespace VTool.App;

public partial class MainWindow : Window
{
    private readonly FirstRunSetupViewModel _viewModel;

    public MainWindow(FirstRunSetupViewModel viewModel)
    {
        _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        InitializeComponent();
        DataContext = viewModel;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e) =>
        await _viewModel.InitializeAsync().ConfigureAwait(true);

    private void OnClosing(object? sender, CancelEventArgs e) => _viewModel.Dispose();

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
