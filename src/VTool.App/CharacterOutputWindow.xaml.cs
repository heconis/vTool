using System.ComponentModel;
using System.Windows;
using VTool.App.ViewModels;

namespace VTool.App;

public partial class CharacterOutputWindow : Window
{
    private readonly CharacterOutputViewModel _viewModel;

    public CharacterOutputWindow(CharacterOutputViewModel viewModel)
    {
        _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        InitializeComponent();
        DataContext = viewModel;
        Closing += OnClosing;
    }

    public void StartAudio() => _viewModel.StartAudio();

    private void OnClosing(object? sender, CancelEventArgs e) => _viewModel.Dispose();
}
