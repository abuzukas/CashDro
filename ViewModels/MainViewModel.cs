using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CashDroPos.ViewModels;

/// <summary>
/// ViewModel for the main POS window. Orchestrates the CashDro sale flow and UI state.
/// </summary>
public partial class MainViewModel : ObservableObject
{
    private readonly CashDroSettings _settings;

    // Delegate injected by the View to open the Settings modal without coupling the ViewModel to WPF
    private readonly Func<CashDroSettings, bool> _openSettingsDialog;

    // Tracks the currently executing CashDro operationId so it can be cancelled
    private string? _activeOperationId;

    // Tracks whether cancellation was triggered from the WPF UI
    private bool _cancelRequested;

    [ObservableProperty]
    private string _amountText = "10.00";

    [ObservableProperty]
    private string _statusMessage = "Ready.";

    // Automatically re-evaluates StartSaleCommand.CanExecute whenever this property changes
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartSaleCommand))]
    private bool _isTransactionRunning;

    // Automatically re-evaluates CancelSaleCommand.CanExecute whenever this property changes
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CancelSaleCommand))]
    private bool _canCancel;

    public MainViewModel(CashDroSettings settings, Func<CashDroSettings, bool> openSettingsDialog)
    {
        _settings = settings;
        _openSettingsDialog = openSettingsDialog;
    }

    // Prevents starting a second sale while one is already in progress
    private bool CanStartSale() => !IsTransactionRunning;

    /// <summary>
    /// Opens the settings popup and updates the status display if the user saved changes.
    /// </summary>
    [RelayCommand]
    private void OpenSettings()
    {
        if (_openSettingsDialog(_settings))
        {
            StatusMessage = $"Settings saved ({(_settings.UseHttps ? "HTTPS" : "HTTP")}://{_settings.IpAddress}).";
        }
    }

    /// <summary>
    /// Runs the full CashDro sale workflow: start -> acknowledge -> poll until "F" -> import.
    /// Evaluates net paid cash to determine whether the transaction was canceled, fully paid, or partial.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanStartSale))]
    private async Task StartSaleAsync()
    {
        // Normalize comma/dot decimal separators and validate positive input
        if (!decimal.TryParse(AmountText.Replace(',', '.'), NumberStyles.Any, CultureInfo.InvariantCulture, out var amount) || amount <= 0)
        {
            StatusMessage = "Please enter a valid positive amount.";
            return;
        }

        IsTransactionRunning = true;
        CanCancel = false;
        _cancelRequested = false;

        try
        {
            using var client = new CashDroClient(_settings);
            StatusMessage = "Starting sale...";

            // 1 & 2. Queue the sale on CashDro and confirm execution
            _activeOperationId = await client.StartSaleAsync(amount);
            await client.AcknowledgeAsync(_activeOperationId);

            // Enable Cancel button now that the operation is executing
            CanCancel = true;
            StatusMessage = $"Operation #{_activeOperationId} running. Waiting for cash...";

            // 3. Poll CashDro every 3 seconds until the operation reaches state "F" (Finalized)
            while (true)
            {
                await Task.Delay(3000);

                CashDroStatus status;
                try
                {
                    status = await client.AskOperationStatusAsync(_activeOperationId);
                }
                catch (TaskCanceledException)
                {
                    // Ignore a single slow poll response and retry on the next cycle
                    StatusMessage = $"Op #{_activeOperationId} | CashDro busy, retrying status check...";
                    continue;
                }

                StatusMessage = $"Op #{_activeOperationId} | State: {status.State}\n" +
                                $"Total: {status.Total / 100m:F2} € | Inserted: {status.TotalIn / 100m:F2} € | Change: {Math.Abs(status.TotalOut) / 100m:F2} €";

                if (status.WithError)
                {
                    StatusMessage += "\nWarning: CashDro reported a hardware error.";
                }

                // 4. Once finalized, import the operation and determine the final payment outcome
                if (status.State == "F")
                {
                    await client.ImportOperationAsync(_activeOperationId);

                    // TotalOut is negative, so TotalIn + TotalOut = net cash retained by CashDro
                    int netPaid = status.TotalIn + status.TotalOut;
                    string outcome;

                    if (netPaid <= 0)
                    {
                        outcome = "TRANSACTION CANCELED (no payment taken).";
                    }
                    else if (status.AmountChangeNotAvailable > 0)
                    {
                        outcome = $"FULLY PAID — Change not available: {status.AmountChangeNotAvailable / 100m:F2} € owed to customer.";
                    }
                    else if (netPaid >= status.Total)
                    {
                        outcome = "TRANSACTION FULLY PAID.";
                    }
                    else
                    {
                        string reason = _cancelRequested ? "Canceled with partial cash retained" : "Partially paid";
                        outcome = $"{reason}: {netPaid / 100m:F2} € of {status.Total / 100m:F2} €.";
                    }

                    StatusMessage += $"\n{outcome}";
                    break;
                }
            }
        }
        catch (Exception ex)
        {
            StatusMessage = $"Error: {ex.Message}";
        }
        finally
        {
            // Always reset transaction state so the UI is ready for the next sale
            _activeOperationId = null;
            IsTransactionRunning = false;
            CanCancel = false;
        }
    }

    /// <summary>
    /// Sends a cancel request (finishOperation type=2) for the active transaction.
    /// The polling loop in StartSaleAsync will detect state "F" and import the cancelled operation.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanCancel))]
    private async Task CancelSaleAsync()
    {
        if (string.IsNullOrEmpty(_activeOperationId)) return;

        // Disable immediately to prevent duplicate cancel calls
        CanCancel = false;
        _cancelRequested = true;

        try
        {
            using var client = new CashDroClient(_settings);
            await client.CancelOperationAsync(_activeOperationId);
            StatusMessage = $"Cancel requested for Op #{_activeOperationId}. Waiting for CashDro to finish...";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Cancel failed: {ex.Message}";
        }
    }
}
