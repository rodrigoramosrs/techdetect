using System.Text.Json;
using TechDetect.Analyzers;
using TechDetect.Core;
using TechDetect.Models;

namespace TechDetect.Scanner;

public class WappalyzerScanner : IDisposable
{
    // Bounds for subresource fetching: a page scan stays a bounded number
    // of requests instead of chasing every referenced asset.
    private const int MaxExternalScripts = 20;
    private const int MaxExternalStylesheets = 10;
    private const int MaxAssetTextLength = 512 * 1024;

    private readonly WappalyzerConfig _config;
    private readonly Requester _requester;
    private readonly HttpAnalyzer _analyzer;
    private readonly List<KeyValuePair<string, Technology>> _probeTechs;
    private readonly bool _fetchRobots;

    public WappalyzerScanner(string? dataDirectory = null)
    {
        _config = WappalyzerConfig.LoadFromEmbeddedOrDisk(dataDirectory);
        _requester = new Requester();
        _analyzer = new HttpAnalyzer(_config);
        _probeTechs = _config.Technologies
            .Where(kvp => kvp.Value.Probe.ValueKind == JsonValueKind.Object)
            .ToList();
        _fetchRobots = _config.Technologies.Values
            .Any(t => t.Robots.ValueKind != JsonValueKind.Undefined);
    }

    public async Task<Dictionary<string, DetectionResult>> AnalyzeAsync(string url, string? cookie = null)
    {
        if (!url.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            url = "https://" + url;

        if (!string.IsNullOrEmpty(cookie))
            _requester.SetCookie(url, cookie);

        var response = await _requester.GetAsync(url);
        if (response == null)
            return new Dictionary<string, DetectionResult>();

        await FetchExternalAssetsAsync(response);
        await FetchRobotsAsync(response);

        var results = _analyzer.Analyze(response, "full");
        await ApplyProbesAsync(results, response.Url);
        return results;
    }

    private async Task FetchExternalAssetsAsync(HttpResponseData page)
    {
        var scriptUrls = ScriptSrcParser.ExtractScriptUrls(page.Url, page.Text);
        if (scriptUrls.Count > 0)
            page.ExternalScripts = await FetchTextsAsync(scriptUrls, MaxExternalScripts);
        var cssUrls = ScriptSrcParser.ExtractStylesheetUrls(page.Url, page.Text);
        if (cssUrls.Count > 0)
            page.ExternalStylesheets = await FetchTextsAsync(cssUrls, MaxExternalStylesheets);
    }

    private async Task FetchRobotsAsync(HttpResponseData page)
    {
        if (!_fetchRobots) return;
        if (!Uri.TryCreate(page.Url, UriKind.Absolute, out var pageUri)) return;
        var robots = await _requester.GetAsync(new Uri(pageUri, "/robots.txt").ToString());
        if (robots is { StatusCode: >= 200 and < 300 })
            page.RobotsText = Truncate(robots.Text, MaxAssetTextLength);
    }

    private async Task ApplyProbesAsync(Dictionary<string, DetectionResult> results, string baseUrl)
    {
        if (_probeTechs.Count == 0) return;
        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var baseUri)) return;
        foreach (var (techName, tech) in _probeTechs)
        {
            if (results.ContainsKey(techName)) continue;
            foreach (var probe in tech.Probe.EnumerateObject())
            {
                if (!Uri.TryCreate(baseUri, probe.Name, out var probeUri)) continue;
                if (!string.Equals(probeUri.Host, baseUri.Host, StringComparison.OrdinalIgnoreCase)) continue;
                var probeResponse = await _requester.GetAsync(probeUri.ToString());
                if (probeResponse == null || probeResponse.StatusCode < 200 || probeResponse.StatusCode >= 400) continue;
                var match = Matcher.MatchPattern(probe.Value, probeResponse.Text);
                if (!match.Matched) continue;
                results[techName] = _analyzer.MakeResult(techName, tech, match.Version, match.Confidence);
                break;
            }
        }
    }

    private async Task<List<string>> FetchTextsAsync(List<string> urls, int maxCount)
    {
        var tasks = urls.Take(maxCount).Select(async url =>
        {
            var asset = await _requester.GetAsync(url);
            return asset is { StatusCode: >= 200 and < 300 } ? Truncate(asset.Text, MaxAssetTextLength) : null;
        });
        var texts = await Task.WhenAll(tasks);
        return texts.Where(t => t != null).Select(t => t!).ToList();
    }

    private static string Truncate(string text, int maxLength)
    {
        return text.Length <= maxLength ? text : text[..maxLength];
    }

    public async Task<Dictionary<string, Dictionary<string, DetectionResult>>> AnalyzeManyAsync(
        IEnumerable<string> urls,
        int maxParallelism = 5,
        string? cookie = null)
    {
        var results = new Dictionary<string, Dictionary<string, DetectionResult>>();
        var semaphore = new SemaphoreSlim(maxParallelism);

        var tasks = urls.Select(async url =>
        {
            await semaphore.WaitAsync();
            try
            {
                var res = await AnalyzeAsync(url, cookie);
                lock (results)
                {
                    results[url] = res;
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"Error analyzing {url}: {ex.Message}");
                lock (results)
                {
                    results[url] = new Dictionary<string, DetectionResult>();
                }
            }
            finally
            {
                semaphore.Release();
            }
        }).ToArray();

        await Task.WhenAll(tasks);
        return results;
    }

    public void Dispose()
    {
        _requester.Dispose();
    }
}
