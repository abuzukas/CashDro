using System.IO;
using System.Text.Json;

namespace CashDroPos;

/// <summary>
/// Holds the connection and POS configuration required for CashDro Web Service calls.
/// </summary>
public class CashDroSettings
{
    // Network address of the CashDro machine (e.g., 192.168.13.168)
    public string IpAddress { get; set; } = "192.168.13.168";

    // CashDro execution user credentials (must have sale permissions on the device)
    public string Username { get; set; } = "admin";
    public string Password { get; set; } = "1234";

    // Optional POS metadata sent with startOperation (max 50 characters each)
    public string PosId { get; set; } = "Terminal1";
    public string PosUser { get; set; } = "Cashier";

    // Protocol and SSL certificate handling options
    public bool UseHttps { get; set; } = true;
    public bool BypassSslValidation { get; set; } = true;

    // Save settings.json alongside the compiled executable
    private static readonly string FilePath = Path.Combine(
        AppDomain.CurrentDomain.BaseDirectory, "settings.json");

    /// <summary>
    /// Loads saved settings from disk, or returns default values if the file does not exist.
    /// </summary>
    public static CashDroSettings Load()
    {
        if (!File.Exists(FilePath)) return new CashDroSettings();
        var json = File.ReadAllText(FilePath);
        return JsonSerializer.Deserialize<CashDroSettings>(json) ?? new CashDroSettings();
    }

    /// <summary>
    /// Serializes and writes the current settings to settings.json.
    /// </summary>
    public void Save()
    {
        var json = JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(FilePath, json);
    }
}
