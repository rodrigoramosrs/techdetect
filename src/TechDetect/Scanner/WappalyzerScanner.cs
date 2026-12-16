using TechDetect.Core;
using TechDetect.Models;

namespace TechDetect.Scanner;

public class WappalyzerScanner : IDisposable
{
    private readonly WappalyzerConfig _config;
    private readonly Requester _requester;
    private readonly HttpAnalyzer _analyzer;

    public WappalyzerScanner(string? dataDirectory = null)
    {
        _config = WappalyzerConfig.LoadFromEmbeddedOrDisk(dataDirectory);
        _requester = new Requester();
        _analyzer = new HttpAnalyzer(_config);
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

        return _analyzer.Analyze(response, "full");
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
