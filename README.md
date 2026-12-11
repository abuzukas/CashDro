# CashDroPos

A WPF (.NET 8) Point-of-Sale desktop application for integrating with **CashDro** cash management machines over the **CashDro3WS** Web Service. Built with the MVVM pattern using `CommunityToolkit.Mvvm`.

## Features

- **Complete Cash Sale Lifecycle**: Executes the full CashDro Web Service flow (`startOperation` → `acknowledgeOperationId` → `askOperationV2` polling → `setOperationImported`).
- **Transaction Cancellation**: Cancel an active sale at any time via `finishOperation` (`type=2`).
- **Automatic Outcome Detection**: Evaluates final amounts (`total`, `totalin`, `totalout`, `amountchangenotavailable`) when the operation reaches state `F` to clearly report whether the transaction was:
  - Fully paid
  - Canceled (no payment taken)
  - Partially paid / canceled with partial cash retained
  - Paid with change not available
- **Settings Popup & Persistence**: Configure CashDro IP, credentials, POS ID, POS User, HTTPS/HTTP mode, and SSL bypass in a modal dialog, persisted locally to `settings.json`.
- **Connection Testing**: Built-in `doTest` check directly from the Settings window.
- **Resilient Communication**: Uses `Authorization: Basic` headers, case-insensitive JSON parsing (supporting both `askOperationV2` and legacy nested `askOperation` responses), 3-second polling intervals, and automatic retry on transient timeouts.

## Project Structure

```text
CashDroPos/
├── CashDroPos.csproj               # .NET 8 WPF project (references CommunityToolkit.Mvvm)
├── App.xaml                        # WPF application definition
├── App.xaml.cs                     # Application entry point
├── CashDroSettings.cs              # Model: connection & POS settings + JSON persistence
├── CashDroClient.cs                # Service: HTTP/HTTPS client for CashDro3WS API
├── MainWindow.xaml                 # View: main sale terminal UI
├── MainWindow.xaml.cs              # Code-behind: wires MainViewModel & hosts SettingsWindow
├── SettingsWindow.xaml             # View: settings popup modal UI
├── SettingsWindow.xaml.cs          # Code-behind: PasswordBox sync & dialog closing
└── ViewModels/
    ├── MainViewModel.cs            # Sale workflow, polling loop, cancel & outcome logic
    └── SettingsViewModel.cs        # Editable settings, Test Connection, Save/Cancel commands
```

## Prerequisites

- **Windows 10 / 11**
- **[.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)** (or newer)
- **Visual Studio 2022** (with the *.NET desktop development* workload) or the .NET CLI
- A **CashDro** machine reachable on your local network

## Getting Started

1. **Clone the repository**
   ```bash
   git clone https://github.com/<your-username>/CashDroPos.git
   cd CashDroPos/CashDroPos
   ```

2. **Restore packages & run**
   ```bash
   dotnet restore
   dotnet run
   ```
   Or open `CashDroPos/CashDroPos.csproj` directly in Visual Studio and press **F5**.

3. **Configure CashDro connection**
   - Click **Settings** in the top-right corner of the main window.
   - Enter your CashDro **IP Address**, **Username**, **Password**, **POS ID**, and **POS User**.
   - Click **Test Connection** to verify communication, then click **Save**.
   - Settings are stored in `settings.json` next to the compiled executable.

## CashDro Web Service Flow

All requests are sent to `<protocol>://<ip>/Cashdro3WS/index3.php` using `Authorization: Basic` authentication:

| Step | Operation | Purpose |
| :--- | :--- | :--- |
| 1 | `startOperation` (`type=4`) | Creates a sale (amount in cents, e.g. `1050` for `10.50 €`) and returns an `operationId`. |
| 2 | `acknowledgeOperationId` | Confirms and starts cash acceptance on the CashDro machine. |
| 3 | `askOperationV2` | Polled every 3 seconds until `"state": "F"` (Finalized) is returned. |
| Optional | `finishOperation` (`type=2`) | Cancels an active sale while executing (`"state": "E"`). |
| 4 | `setOperationImported` | Confirms to CashDro that the POS has processed the finalized transaction. |

## SSL / HTTP Notes

- **HTTPS (Default, Port 443)**: CashDro uses a self-signed SSL certificate by default. Keep **Use HTTPS (SSL)** and **Bypass Self-Signed SSL Validation** checked in Settings, or install a custom certificate on CashDro via USB (`/cashdro/ssl/private.key` and `/cashdro/ssl/certificate.crt`) and trust it on Windows.
- **HTTP (Port 80)**: To disable SSL, log in to CashDro as a technical user, enable **Enable HTTP** under *Configuration → General parameters → Web integration*, reboot the CashDro unit, and uncheck **Use HTTPS (SSL)** in the app's Settings.

## Troubleshooting

- **Cannot reach CashDro / Timeout**:
  - Verify your PC and CashDro are on the same subnet (`ipconfig` and `ping <CashDro-IP>`).
  - Verify the target port is open in PowerShell:
    ```powershell
    Test-NetConnection -ComputerName <CashDro-IP> -Port 443
    ```
  - Test the endpoint directly in a browser:
    ```text
    https://<CashDro-IP>/Cashdro3WS/index3.php?operation=doTest&name=<user>&password=<pass>
    ```
    A working connection returns `{"code":1,"response":{"errorMessage":"none"}}`.

## License

This project is provided as-is for CashDro integration development. Add your preferred open-source license (e.g., MIT) here.
