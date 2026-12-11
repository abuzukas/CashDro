using System.Windows;
using CashDroPos.ViewModels;

namespace CashDroPos;

/// <summary>
/// Code-behind for the main POS window. Wires up the DataContext and modal dialog hosting.
/// </summary>
public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();

        // Load persisted configuration and attach MainViewModel as the DataContext
        var settings = CashDroSettings.Load();
        DataContext = new MainViewModel(settings, ShowSettingsDialog);
    }

    /// <summary>
    /// Instantiates and displays the SettingsWindow modal centered over MainWindow.
    /// </summary>
    private bool ShowSettingsDialog(CashDroSettings settings)
    {
        var vm = new SettingsViewModel(settings);
        var dialog = new SettingsWindow(vm) { Owner = this };
        return dialog.ShowDialog() == true;
    }
}
