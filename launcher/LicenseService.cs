using System.IO;
using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;

namespace NexusLauncher;

internal sealed record LicenseResult(bool Valid, DateTimeOffset? ExpiresAt, string Message);

internal static class LicenseService
{
    private const string ApiBase = "https://nexus-client1.vercel.app/api/license";
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };
    private static readonly string LicensePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "NEXUS Launcher", "license.json");

    public static async Task<LicenseResult> ActivateAsync(string key)
    {
        if (string.IsNullOrWhiteSpace(key))
            return new LicenseResult(false, null, "Введи лицензионный ключ.");
        var result = await SendAsync("activate", key.Trim());
        if (result.Valid)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(LicensePath)!);
            await File.WriteAllTextAsync(LicensePath, JsonSerializer.Serialize(new StoredLicense(key.Trim())));
        }
        return result;
    }

    public static async Task<(bool Success, string Key, DateTimeOffset? ExpiresAt, string Message)> CreateLicenseAsync(string adminSecret, int durationDays)
    {
        if (string.IsNullOrWhiteSpace(adminSecret))
            return (false, "", null, "Введи секрет администратора.");
        if (durationDays is not (30 or 90))
            return (false, "", null, "Выбери срок 30 или 90 дней.");

        using var request = new HttpRequestMessage(HttpMethod.Post, "https://nexus-client1.vercel.app/api/admin/create-license");
        request.Headers.Add("x-admin-secret", adminSecret.Trim());
        request.Content = JsonContent.Create(new { durationDays });
        using var response = await Http.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();
        using var document = JsonDocument.Parse(string.IsNullOrWhiteSpace(body) ? "{}" : body);
        var root = document.RootElement;
        if (!response.IsSuccessStatusCode)
        {
            var error = root.TryGetProperty("error", out var errorElement)
                ? errorElement.GetString() ?? "Сервер отклонил запрос."
                : "Не удалось создать ключ.";
            return (false, "", null, error);
        }

        var key = root.TryGetProperty("key", out var keyElement) ? keyElement.GetString() ?? "" : "";
        DateTimeOffset? expiresAt = null;
        if (root.TryGetProperty("expiresAt", out var expiryElement) &&
            DateTimeOffset.TryParse(expiryElement.GetString(), out var parsed))
            expiresAt = parsed;
        return string.IsNullOrWhiteSpace(key)
            ? (false, "", null, "Сервер не вернул ключ.")
            : (true, key, expiresAt, $"Создан ключ на {durationDays} дней.");
    }

    public static async Task<LicenseResult> ValidateAsync()
    {
        if (!File.Exists(LicensePath))
            return new LicenseResult(false, null, "Лицензия не активирована. Введи ключ, полученный после оплаты.");
        try
        {
            var stored = JsonSerializer.Deserialize<StoredLicense>(await File.ReadAllTextAsync(LicensePath));
            if (string.IsNullOrWhiteSpace(stored?.Key))
                return new LicenseResult(false, null, "Лицензионный ключ не найден.");
            return await SendAsync("validate", stored.Key);
        }
        catch (Exception ex)
        {
            return new LicenseResult(false, null, "Не удалось проверить лицензию: " + ex.Message);
        }
    }

    private static async Task<LicenseResult> SendAsync(string action, string key)
    {
        var deviceId = GetDeviceId();
        using var response = await Http.PostAsJsonAsync($"{ApiBase}/{action}", new { key, deviceId });
        var body = await response.Content.ReadAsStringAsync();
        using var document = JsonDocument.Parse(string.IsNullOrWhiteSpace(body) ? "{}" : body);
        var root = document.RootElement;
        var valid = response.IsSuccessStatusCode &&
                    root.TryGetProperty("valid", out var validElement) &&
                    validElement.ValueKind == JsonValueKind.True;
        var message = root.TryGetProperty("error", out var errorElement)
            ? errorElement.GetString() ?? "Проверка лицензии не пройдена."
            : valid ? "Лицензия активна." : "Сервер лицензий отклонил запрос.";
        DateTimeOffset? expiresAt = null;
        if (root.TryGetProperty("expiresAt", out var expiryElement) &&
            DateTimeOffset.TryParse(expiryElement.GetString(), out var parsed))
            expiresAt = parsed;
        return new LicenseResult(valid, expiresAt, message);
    }

    private static string GetDeviceId()
    {
        var machineGuid = Registry.GetValue(
            @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Cryptography", "MachineGuid", null)?.ToString();
        var stableId = string.IsNullOrWhiteSpace(machineGuid)
            ? Environment.MachineName + "|" + Environment.UserName
            : machineGuid;
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("NEXUS-DEVICE|" + stableId)));
    }

    private sealed record StoredLicense(string Key);
}