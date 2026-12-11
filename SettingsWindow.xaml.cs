using System.Windows;
using CashDroPos.ViewModels;

namespace CashDroPos;

/// <summary>
/// Code-behind for the Settings modal dialog. Contains only View-specific glue logic.
/// </summary>
public partial class SettingsWindow : Window
{
    private readonly SettingsViewModel _viewModel;

    public SettingsWindow(SettingsViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = _viewModel;

        // Populate PasswordBox manually since Password is not a DependencyProperty
        TxtPass.Password = _viewModel.Password;

        // Close the modal window when the ViewModel triggers Save or Cancel
        _viewModel.CloseRequested += result =>
        {
            DialogResult = result;
            Close();
        };
    }

    /// <summary>
    /// Pushes PasswordBox changes back to the ViewModel.
    /// </summary>
    private void TxtPass_PasswordChanged(object sender, RoutedEventArgs e)
    {
        _viewModel.Password = TxtPass.Password;
    }
}
