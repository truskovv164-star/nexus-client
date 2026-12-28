using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;

namespace NexusLauncher;

internal sealed record LicenseResult(bool Valid, DateTimeOffset? ExpiresAt, string Message);

internal static class LicenseService
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };

    // Temporary unlimited-access mode. No key, activation, server connection,
    // device binding, or expiration date is required to launch the game.
    public static Task<LicenseResult> ActivateAsync(string key) =>
        Task.FromResult(new LicenseResult(true, null, "Доступ без ограничений."));

    public static Task<LicenseResult> ValidateAsync() =>
        Task.FromResult(new LicenseResult(true, null, "Доступ без ограничений."));

    // Keep the owner-only key generator available for a future subscription release.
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
}
