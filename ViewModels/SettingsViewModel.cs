using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CashDroPos.ViewModels;

/// <summary>
/// ViewModel for the Settings popup window. Holds editable copies of settings until saved.
/// </summary>
public partial class SettingsViewModel : ObservableObject
{
    // Reference to the live settings instance; only mutated when Save() is called
    private readonly CashDroSettings _targetSettings;

    // Notifies the View to close the modal dialog with the given DialogResult (true = saved, false = cancelled)
    public event Action<bool>? CloseRequested;

    // Source-generated observable properties bound to the SettingsWindow form controls
    [ObservableProperty] private string _ipAddress;
    [ObservableProperty] private string _username;
    [ObservableProperty] private string _password;
    [ObservableProperty] private string _posId;
    [ObservableProperty] private string _posUser;
    [ObservableProperty] private bool _useHttps;
    [ObservableProperty] private bool _bypassSslValidation;
    [ObservableProperty] private string _testStatus = string.Empty;

    public SettingsViewModel(CashDroSettings settings)
    {
        _targetSettings = settings;

        // Copy current values into editable fields so cancelling discards unsaved changes
        _ipAddress = settings.IpAddress;
        _username = settings.Username;
        _password = settings.Password;
        _posId = settings.PosId;
        _posUser = settings.PosUser;
        _useHttps = settings.UseHttps;
        _bypassSslValidation = settings.BypassSslValidation;
    }

    /// <summary>
    /// Builds a temporary CashDroSettings object from the current UI inputs for connection testing.
    /// </summary>
    private CashDroSettings BuildPreviewSettings() => new()
    {
        IpAddress = IpAddress.Trim(),
        Username = Username.Trim(),
        Password = Password,
        PosId = PosId.Trim(),
        PosUser = PosUser.Trim(),
        UseHttps = UseHttps,
        BypassSslValidation = BypassSslValidation
    };

    /// <summary>
    /// Tests connectivity against CashDro using the unsaved form values.
    /// </summary>
    [RelayCommand]
    private async Task TestConnectionAsync()
    {
        TestStatus = "Testing connection...";
        try
        {
            using var client = new CashDroClient(BuildPreviewSettings());
            await client.TestConnectionAsync();
            TestStatus = "Connection successful.";
        }
        catch (Exception ex)
        {
            TestStatus = $"Failed: {ex.Message}";
        }
    }

    /// <summary>
    /// Commits form values to the shared settings object, persists to disk, and closes the dialog.
    /// </summary>
    [RelayCommand]
    private void Save()
    {
        _targetSettings.IpAddress = IpAddress.Trim();
        _targetSettings.Username = Username.Trim();
        _targetSettings.Password = Password;
        _targetSettings.PosId = PosId.Trim();
        _targetSettings.PosUser = PosUser.Trim();
        _targetSettings.UseHttps = UseHttps;
        _targetSettings.BypassSslValidation = BypassSslValidation;

        _targetSettings.Save();
        CloseRequested?.Invoke(true);
    }

    /// <summary>
    /// Discards changes and requests the dialog to close.
    /// </summary>
    [RelayCommand]
    private void Cancel() => CloseRequested?.Invoke(false);
}
