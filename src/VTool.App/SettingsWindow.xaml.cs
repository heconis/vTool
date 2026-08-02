using System.Windows;
using VTool.App.ViewModels;

namespace VTool.App;

public partial class SettingsWindow : Window
{
    private readonly CharacterOutputViewModel _viewModel;

    public SettingsWindow(CharacterOutputViewModel viewModel)
    {
        _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        InitializeComponent();
        DataContext = viewModel;
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();

    private void OnResetPlacementClick(object sender, RoutedEventArgs e) =>
        _viewModel.ResetAvatarPlacement();
}
