using System.ComponentModel;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Server;
using TechDetect.Core;
using TechDetect.Scanner;

namespace TechDetect.Cli;

[McpServerToolType]
public sealed class TechDetectMcpTools
{
    [McpServerTool(Name = "detect_technology", Title = "Detect technologies", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = true)]
    [Description("Detect the technologies used by a URL (headers, HTML, cookies, meta tags, script sources and contents, DOM, JS globals, visible text, inline/referenced styles, robots.txt and probe paths) using the embedded Wappalyzer catalog.")]
    public async Task<string> DetectTechnologyAsync(
        [Description("Target URL")] string url,
        [Description("Minimum confidence 0-100")] int minConfidence = 0,
        [Description("Optional cookie header value")] string? cookie = null,
        CancellationToken cancellationToken = default)
    {
        using var scanner = new WappalyzerScanner();
        var results = await scanner.AnalyzeAsync(url, cookie);
        cancellationToken.ThrowIfCancellationRequested();
        var payload = new UrlTechnologiesResult
        {
            Url = url,
            Technologies = ToDetected(results.Values, minConfidence)
        };
        return JsonSerializer.Serialize(payload, CliJsonContext.Default.UrlTechnologiesResult);
    }

    [McpServerTool(Name = "detect_many", Title = "Detect technologies for many URLs", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = true)]
    [Description("Detect technologies for multiple URLs in batch.")]
    public async Task<string> DetectManyAsync(
        [Description("Target URLs")] string[] urls,
        [Description("Minimum confidence 0-100")] int minConfidence = 0,
        CancellationToken cancellationToken = default)
    {
        using var scanner = new WappalyzerScanner();
        var map = await scanner.AnalyzeManyAsync(urls);
        cancellationToken.ThrowIfCancellationRequested();
        var payload = urls.Select(url => new UrlTechnologiesResult
        {
            Url = url,
            Technologies = map.TryGetValue(url, out var results)
                ? ToDetected(results.Values, minConfidence)
                : new List<DetectedTechnology>()
        }).ToList();
        return JsonSerializer.Serialize(payload, CliJsonContext.Default.ListUrlTechnologiesResult);
    }

    [McpServerTool(Name = "get_catalog_info", Title = "Get catalog info", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Get embedded catalog statistics and the TechDetect version.")]
    public string GetCatalogInfo()
    {
        var config = WappalyzerConfig.LoadFromEmbedded();
        var payload = new CatalogInfo
        {
            Technologies = config.Technologies.Count,
            Categories = config.Categories.Count,
            Groups = config.Groups.Count,
            Version = typeof(Program).Assembly.GetName().Version?.ToString() ?? ""
        };
        return JsonSerializer.Serialize(payload, CliJsonContext.Default.CatalogInfo);
    }

    private static List<DetectedTechnology> ToDetected(IEnumerable<TechDetect.Models.DetectionResult> results, int minConfidence)
    {
        return results
            .Where(t => t.Confidence >= minConfidence)
            .OrderByDescending(t => t.Confidence)
            .Select(t => new DetectedTechnology
            {
                Name = t.Name,
                Version = t.Version,
                Confidence = t.Confidence,
                Categories = t.Categories,
                Groups = t.Groups
            })
            .ToList();
    }
}

public sealed class CatalogInfo
{
    public int Technologies { get; set; }
    public int Categories { get; set; }
    public int Groups { get; set; }
    public string Version { get; set; } = "";
}
