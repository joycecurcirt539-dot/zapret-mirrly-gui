using System;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace ZapretMirrlyGUI.Services;

public static class IspService
{
    private static readonly HttpClient _httpClient = CreateSecureHttpClient();
    public static string CachedIspName { get; private set; } = "";

    public static bool IsUnknownIsp(string? val) =>
        string.IsNullOrWhiteSpace(val) ||
        string.Equals(val, "Не определен", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(val, "Unknown", StringComparison.OrdinalIgnoreCase);
    private static bool _isFetching = false;

    private static HttpClient CreateSecureHttpClient()
    {
        // Strict default OS TLS validation and disabled auto-redirects to prevent HTTP downgrade.
        var handler = new HttpClientHandler
        {
            AllowAutoRedirect = false
        };
        var client = new HttpClient(handler)
        {
            Timeout = TimeSpan.FromSeconds(3.5)
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("ZapretMirrlyGUI/2.0.1");
        return client;
    }

    public static async Task<string> GetIspNameAsync()
    {
        if (!IsUnknownIsp(CachedIspName))
            return CachedIspName;

        if (_isFetching)
            return IsUnknownIsp(CachedIspName) ? LocalizationService.T("Не определен", "Unknown") : CachedIspName;

        _isFetching = true;

        try
        {
            string? resolved = await TryIpWhoIsAsync()
                ?? await TryIpInfoAsync()
                ?? await TryYandexAsync();

            if (!string.IsNullOrWhiteSpace(resolved))
            {
                CachedIspName = CleanIspName(resolved);
            }
        }
        finally
        {
            _isFetching = false;
        }

        return IsUnknownIsp(CachedIspName) ? LocalizationService.T("Не определен", "Unknown") : CachedIspName;
    }

    private static async Task<string?> TryIpWhoIsAsync()
    {
        try
        {
            var response = await _httpClient.GetStringAsync("https://ipwho.is/?fields=success,connection");
            using var doc = JsonDocument.Parse(response);
            var root = doc.RootElement;

            if (root.TryGetProperty("success", out var successProp) &&
                successProp.ValueKind == JsonValueKind.True &&
                root.TryGetProperty("connection", out var conn))
            {
                string isp = conn.TryGetProperty("isp", out var ispProp) ? ispProp.GetString() ?? "" : "";
                string org = conn.TryGetProperty("org", out var orgProp) ? orgProp.GetString() ?? "" : "";
                string candidate = !string.IsNullOrWhiteSpace(isp) ? isp : org;
                if (!string.IsNullOrWhiteSpace(candidate))
                    return candidate;
            }
        }
        catch { }

        return null;
    }

    private static async Task<string?> TryIpInfoAsync()
    {
        try
        {
            var response = await _httpClient.GetStringAsync("https://ipinfo.io/json");
            using var doc = JsonDocument.Parse(response);
            if (doc.RootElement.TryGetProperty("org", out var orgProp))
            {
                string org = orgProp.GetString() ?? "";
                string stripped = Regex.Replace(org, @"^AS\d+\s+", "", RegexOptions.IgnoreCase).Trim();
                if (!string.IsNullOrWhiteSpace(stripped))
                    return stripped;
            }
        }
        catch { }

        return null;
    }

    private static async Task<string?> TryYandexAsync()
    {
        try
        {
            var yndxRes = await _httpClient.GetStringAsync("https://speed.yandex.ru/api/v2/as_info");
            using var doc = JsonDocument.Parse(yndxRes);
            if (doc.RootElement.TryGetProperty("name", out var yndxName))
            {
                string name = yndxName.GetString() ?? "";
                if (!string.IsNullOrWhiteSpace(name))
                    return name;
            }
        }
        catch { }

        return null;
    }

    private static string CleanIspName(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return LocalizationService.T("Не определен", "Unknown");

        var printable = new string(raw.Where(c => !char.IsControl(c)).ToArray());

        // Remove common corporate abbreviations for cleaner UI rendering
        string cleaned = Regex.Replace(
                printable,
                @"\b(PJSC|JSC|LLC|ПАО|ООО|АО)\b",
                "",
                RegexOptions.IgnoreCase)
            .Trim();

        cleaned = Regex.Replace(cleaned, @"\s{2,}", " ");
        if (cleaned.Length > 64)
            cleaned = cleaned.Substring(0, 64).TrimEnd();

        return string.IsNullOrWhiteSpace(cleaned) ? printable.Trim() : cleaned;
    }
}
