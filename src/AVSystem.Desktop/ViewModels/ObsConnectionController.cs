using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using AVSystem.Infrastructure.Obs;

namespace AVSystem.Desktop.ViewModels;

public sealed class ObsConnectionController(ObsMonitor monitor)
{
    private readonly ObsConnectionSettingsStore store = new();
    private CancellationTokenSource? lifetime;
    private Task? running;
    public ObsConnectionSettings Settings { get; private set; } = new();
    public bool HasSavedPassword { get; private set; }
    public bool IsBusy { get; private set; }
    public bool IsMonitoring => running is { IsCompleted: false };
    public string Status { get; private set; } = "Enter the OBS server details, then Test Connection or Connect.";
    public void Load()
    {
        try { Settings = store.Load(); HasSavedPassword = store.HasPassword; }
        catch (Exception ex) when (IsSettingsError(ex)) { Status = "Saved OBS settings could not be loaded. Enter the details and password again, then save."; }
    }
    private static bool IsSettingsError(Exception ex) => ex is IOException or UnauthorizedAccessException or CryptographicException or JsonException or ArgumentException or PlatformNotSupportedException or FormatException;
    public async Task ExecuteAsync(string action, ObsConnectionSettings settings, string? enteredPassword, bool remember)
    {
        if (IsBusy) return;
        IsBusy = true;
        try
        {
            if (action == "disconnect") { await StopAsync(); Status = "Disconnected. OBS production and timer operation are unchanged."; return; }
            var endpoint = settings.Endpoint();
            if (action == "save")
            {
                store.Save(settings, enteredPassword, remember); Settings = settings; HasSavedPassword = store.HasPassword;
                Status = "Settings saved. " + (HasSavedPassword ? "Password protected by Windows DPAPI for this user." : "No password is stored.") + (IsMonitoring ? " Reconnect to apply them to the active connection." : "");
                return;
            }
            var password = enteredPassword ?? store.ReadPassword();
            if (action == "test")
            {
                Status = "Testing read-only connection…";
                var result = await monitor.TestConnectionAsync(endpoint, password);
                Status = result.Message + " Test does not save settings or change the monitoring connection.";
                return;
            }
            if (action != "connect") throw new ArgumentException("Unknown connection action.");
            await StopAsync();
            store.Save(settings, remember ? password : null, remember); Settings = settings; HasSavedPassword = store.HasPassword;
            lifetime = new();
            running = monitor.RunAsync(endpoint, password, lifetime.Token);
            Status = "Monitoring started. The connection status below reports the actual OBS response. Failed connections retry automatically until Disconnect.";
        }
        catch (Exception ex) when (IsSettingsError(ex))
        {
            Status = ex is ArgumentException ? "Invalid endpoint. Use a hostname/IP only and port 1–65535; no URL, path or embedded credentials."
                : ex is CryptographicException or FormatException ? "Windows could not unlock the saved password. Enter it again or uncheck Remember password and save to remove it."
                : "Could not read or save OBS settings. Check access to this Windows user's local application data folder.";
        }
        finally { IsBusy = false; }
    }
    public async Task StopAsync()
    {
        lifetime?.Cancel();
        try { if (running != null) await running; }
        catch (OperationCanceledException) { }
        finally { lifetime?.Dispose(); lifetime = null; running = null; monitor.MarkDisconnected(); }
    }
}
