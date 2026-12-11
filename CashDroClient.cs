using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace CashDroPos;

/// <summary>
/// Represents the current status of a CashDro transaction returned by askOperationV2.
/// </summary>
public class CashDroStatus
{
    // I = Pending acknowledge, Q = Queued, E = Executing, F = Finalized
    public string State { get; set; } = "";

    // All monetary values from CashDro are returned multiplied by 100 (in cents)
    public int Total { get; set; }
    public int TotalIn { get; set; }

    // Dispensed change is returned by CashDro as a negative integer (e.g., -5 for 0.05 €)
    public int TotalOut { get; set; }

    // Change amount that CashDro could not dispense due to insufficient coins/bills (in cents)
    public int AmountChangeNotAvailable { get; set; }

    // True if a CashDro hardware device (coin/bill acceptor or recycler) is in an error state
    public bool WithError { get; set; }
}

/// <summary>
/// HTTP client wrapper for communicating with the CashDro3WS Web Service.
/// </summary>
public class CashDroClient : IDisposable
{
    private readonly CashDroSettings _settings;
    private readonly HttpClient _http;

    public CashDroClient(CashDroSettings settings)
    {
        _settings = settings;
        var handler = new HttpClientHandler();

        // Allow connecting to CashDro's default self-signed SSL certificate if bypass is enabled
        if (_settings.UseHttps && _settings.BypassSslValidation)
        {
            handler.ServerCertificateCustomValidationCallback =
                HttpClientHandler.DangerousAcceptAnyServerCertificateValidator;
        }

        // 30-second timeout to handle slower CashDro hardware responses during initialization/change dispensing
        _http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(30) };

        // Send credentials via Authorization: Basic header instead of URL query parameters
        var creds = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{_settings.Username}:{_settings.Password}"));
        _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", creds);
    }

    // Target endpoint for all CashDro Web Service calls (index3.php supports askOperationV2)
    private string BaseUrl =>
        $"{(_settings.UseHttps ? "https" : "http")}://{_settings.IpAddress}/Cashdro3WS/index3.php";

    /// <summary>
    /// Case-insensitive JSON property lookup. Prevents KeyNotFoundException when CashDro
    /// uses different casing (e.g., "operationid" vs "operationId") or omits optional fields.
    /// </summary>
    private static bool TryGetProp(JsonElement element, string name, out JsonElement value)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in element.EnumerateObject())
            {
                if (string.Equals(prop.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    value = prop.Value;
                    return true;
                }
            }
        }
        value = default;
        return false;
    }

    /// <summary>
    /// Safely reads a property as a string, returning a fallback if missing.
    /// </summary>
    private static string GetStringOrDefault(JsonElement element, string name, string fallback = "")
    {
        if (!TryGetProp(element, name, out var val)) return fallback;
        return val.ValueKind == JsonValueKind.String ? val.GetString() ?? fallback : val.ToString();
    }

    /// <summary>
    /// Safely reads a property as an integer (handles both JSON numbers and quoted numeric strings).
    /// </summary>
    private static int GetIntOrDefault(JsonElement element, string name, int fallback = 0)
    {
        if (!TryGetProp(element, name, out var val)) return fallback;
        if (val.ValueKind == JsonValueKind.Number && val.TryGetInt32(out var num)) return num;
        return int.TryParse(val.ToString(), out var parsed) ? parsed : fallback;
    }

    /// <summary>
    /// Safely reads a property as a boolean (handles both JSON booleans and "true"/"false" strings).
    /// </summary>
    private static bool GetBoolOrDefault(JsonElement element, string name, bool fallback = false)
    {
        if (!TryGetProp(element, name, out var val)) return fallback;
        if (val.ValueKind == JsonValueKind.True) return true;
        if (val.ValueKind == JsonValueKind.False) return false;
        return string.Equals(val.ToString(), "true", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Executes a GET request against CashDro and validates that the JSON response code is 1 (success).
    /// </summary>
    private async Task<JsonDocument> SendAsync(string query, CancellationToken ct = default)
    {
        var response = await _http.GetAsync($"{BaseUrl}?{query}", ct);
        response.EnsureSuccessStatusCode();

        var json = await response.Content.ReadAsStringAsync(ct);
        var doc = JsonDocument.Parse(json);

        // CashDro returns code = 1 on success, and negative codes (e.g., -1, -2, -99) on failure
        var code = GetIntOrDefault(doc.RootElement, "code", -9999);
        if (code != 1)
        {
            var err = "Unknown error";
            if (TryGetProp(doc.RootElement, "response", out var resp))
            {
                err = GetStringOrDefault(resp, "errorMessage", resp.ToString());
            }
            throw new Exception($"CashDro Error ({code}): {err}");
        }

        return doc;
    }

    /// <summary>
    /// Verifies network connectivity and user credentials using the doTest operation.
    /// </summary>
    public async Task<bool> TestConnectionAsync()
    {
        using var _ = await SendAsync("operation=doTest");
        return true;
    }

    /// <summary>
    /// Step 1: Requests a new Sale transaction (type=4) and returns the assigned operationId.
    /// </summary>
    public async Task<string> StartSaleAsync(decimal amountEuros, string aliasId = "")
    {
        // CashDro expects amounts multiplied by 100 (e.g., 10.50 € -> "1050")
        int amountCents = (int)Math.Round(amountEuros * 100m);
        var parameters = Uri.EscapeDataString($"{{\"amount\":\"{amountCents}\"}}");

        var query = $"operation=startOperation&type=4" +
                    $"&posid={Uri.EscapeDataString(_settings.PosId)}" +
                    $"&posuser={Uri.EscapeDataString(_settings.PosUser)}" +
                    $"&aliasid={Uri.EscapeDataString(aliasId)}" +
                    $"&parameters={parameters}";

        using var doc = await SendAsync(query);

        if (TryGetProp(doc.RootElement, "response", out var resp))
        {
            // Standard structure: response.operation.operationId
            if (TryGetProp(resp, "operation", out var op) && TryGetProp(op, "operationId", out var opId))
                return opId.ToString();

            // Fallback structure: response.operationId
            if (TryGetProp(resp, "operationId", out var directOpId))
                return directOpId.ToString();
        }

        // If operationId is still missing, surface the raw JSON to aid debugging
        throw new Exception($"operationId not found in CashDro response: {doc.RootElement}");
    }

    /// <summary>
    /// Step 2: Confirms the operationId so CashDro begins accepting cash.
    /// </summary>
    public async Task AcknowledgeAsync(string operationId)
    {
        using var _ = await SendAsync($"operation=acknowledgeOperationId&operationId={operationId}");
    }

    /// <summary>
    /// Step 3: Polls the current transaction status using askOperationV2 (flat JSON structure).
    /// Also safely unwraps nested response.operation.operation if returned by older firmware.
    /// </summary>
    public async Task<CashDroStatus> AskOperationStatusAsync(string operationId, CancellationToken ct = default)
    {
        using var doc = await SendAsync($"operation=askOperationV2&operationId={operationId}", ct);

        if (!TryGetProp(doc.RootElement, "response", out var resp))
            throw new Exception($"Unexpected askOperationV2 response: {doc.RootElement}");

        // Handle both flat askOperationV2 (response.operation) and nested askOperation (response.operation.operation)
        var op = TryGetProp(resp, "operation", out var opNode) ? opNode : resp;
        if (TryGetProp(op, "operation", out var innerOp) && innerOp.ValueKind == JsonValueKind.Object)
        {
            op = innerOp;
        }

        return new CashDroStatus
        {
            State = GetStringOrDefault(op, "state"),
            Total = GetIntOrDefault(op, "total"),
            TotalIn = GetIntOrDefault(op, "totalin"),
            TotalOut = GetIntOrDefault(op, "totalout"),
            AmountChangeNotAvailable = GetIntOrDefault(op, "amountchangenotavailable"),
            // Check withError on response first, then fall back to operation
            WithError = GetBoolOrDefault(resp, "withError") || GetBoolOrDefault(op, "withError")
        };
    }

    /// <summary>
    /// Cancels an active transaction (type=2 = Cancel; type=1 would Finalize).
    /// </summary>
    public async Task CancelOperationAsync(string operationId)
    {
        using var _ = await SendAsync($"operation=finishOperation&operationId={operationId}&type=2");
    }

    /// <summary>
    /// Step 4: Marks a finalized ("F") transaction as imported/processed by the POS.
    /// </summary>
    public async Task ImportOperationAsync(string operationId)
    {
        using var _ = await SendAsync($"operation=setOperationImported&operationId={operationId}");
    }

    public void Dispose() => _http.Dispose();
}
