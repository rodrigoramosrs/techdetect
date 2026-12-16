using System.Net;

namespace TechDetect.Core;

public class HttpResponseData
{
    public string Url { get; set; } = "";
    public string Text { get; set; } = "";
    public Dictionary<string, string> Headers { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> Cookies { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public string? ContentType { get; set; }
    public int StatusCode { get; set; }
    // Contents of external scripts/stylesheets referenced by the page,
    // fetched (bounded) by the scanner; empty for direct analyzer use.
    public List<string> ExternalScripts { get; set; } = new();
    public List<string> ExternalStylesheets { get; set; } = new();
    public string RobotsText { get; set; } = "";
}

public class Requester : IDisposable
{
    private readonly HttpClient _client;
    private readonly CookieContainer _cookieContainer;

    public Requester()
    {
        _cookieContainer = new CookieContainer();
        var handler = new HttpClientHandler
        {
            CookieContainer = _cookieContainer,
            AllowAutoRedirect = true,
            ServerCertificateCustomValidationCallback = (_, _, _, _) => true,
            MaxAutomaticRedirections = 10,
        };

        _client = new HttpClient(handler)
        {
            Timeout = TimeSpan.FromSeconds(30),
            DefaultRequestHeaders =
            {
                { "User-Agent", "Mozilla/5.0 (X11; Linux x86_64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36" },
                { "Accept", "text/html,application/xhtml+xml,application/xml;q=0.9,image/avif,image/webp,*/*;q=0.8" },
                { "Accept-Language", "en-US,en;q=0.5" },
                { "Accept-Encoding", "deflate" },
                { "DNT", "1" },
                { "Upgrade-Insecure-Requests", "1" },
                { "Sec-Fetch-Dest", "document" },
                { "Sec-Fetch-Mode", "navigate" },
                { "Sec-Fetch-Site", "none" },
                { "Sec-Fetch-User", "?1" },
            }
        };
    }

    public void SetCookie(string url, string cookieString)
    {
        if (string.IsNullOrEmpty(cookieString)) return;
        var uri = new Uri(url);
        _cookieContainer.SetCookies(uri, cookieString);
    }

    public async Task<HttpResponseData?> GetAsync(string url)
    {
        try
        {
            using var response = await _client.GetAsync(url);
            var text = await response.Content.ReadAsStringAsync();

            var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var h in response.Headers)
                headers[h.Key] = string.Join(", ", h.Value);
            foreach (var h in response.Content.Headers)
                headers[h.Key] = string.Join(", ", h.Value);

            var cookies = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (response.Headers.TryGetValues("Set-Cookie", out var setCookies))
            {
                foreach (var sc in setCookies)
                {
                    var parts = sc.Split(';')[0].Split('=', 2);
                    if (parts.Length == 2)
                        cookies[parts[0].Trim()] = parts[1].Trim();
                }
            }

            return new HttpResponseData
            {
                Url = response.RequestMessage?.RequestUri?.ToString() ?? url,
                Text = text,
                Headers = headers,
                Cookies = cookies,
                ContentType = response.Content.Headers.ContentType?.ToString(),
                StatusCode = (int)response.StatusCode,
            };
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Request error: {ex.Message}");
            return null;
        }
    }

    public void Dispose() => _client.Dispose();
}
