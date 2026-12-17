using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using TechDetect.Scanner;

namespace TechDetect.Cli;

public static class Program
{
    public static async Task<int> Main(string[] args)
    {
        if (args.Length == 0)
        {
            PrintUsage();
            return 1;
        }

        var command = args[0].ToLowerInvariant();
        var rest = args[1..];

        try
        {
            switch (command)
            {
                case "detect":
                case "--detect":
                case "-d":
                    return await RunDetectAsync(rest);
                case "batch":
                case "--batch":
                case "-b":
                    return await RunBatchAsync(rest);
                case "--mcp":
                case "mcp":
                    return await RunMcpAsync(rest);
                case "--version":
                case "version":
                    Console.WriteLine("TechDetect CLI v" + typeof(Program).Assembly.GetName().Version);
                    return 0;
                case "--help":
                case "-h":
                case "help":
                    PrintUsage();
                    return 0;
                default:
                    Console.Error.WriteLine("Unknown command: " + command);
                    PrintUsage();
                    return 1;
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("Error: " + ex.Message);
            return 1;
        }
    }

    private static async Task<int> RunMcpAsync(string[] args)
    {
        var transport = "stdio";
        for (var i = 0; i < args.Length; i++)
        {
            if (args[i] == "--transport" && i + 1 < args.Length)
                transport = args[++i];
        }
        if (!transport.Equals("stdio", StringComparison.OrdinalIgnoreCase))
        {
            Console.Error.WriteLine("Unsupported MCP transport: " + transport + ". This build supports stdio only (pass --mcp or --mcp --transport stdio).");
            return 1;
        }

        var builder = Host.CreateApplicationBuilder();
        builder.Logging.AddConsole(options => options.LogToStandardErrorThreshold = LogLevel.Trace);
        builder.Services
            .AddMcpServer(options =>
            {
                options.ServerInfo = new Implementation
                {
                    Name = "TechDetect",
                    Version = typeof(Program).Assembly.GetName().Version?.ToString() ?? "1.0.1"
                };
                options.ServerInstructions = "TechDetect technology fingerprinting: use detect_technology for one URL, detect_many for batches, get_catalog_info for catalog statistics.";
            })
            .WithStdioServerTransport()
            .WithTools<TechDetectMcpTools>();
        await builder.Build().RunAsync();
        return 0;
    }

    private sealed class Options
    {
        public List<string> Urls { get; } = new();
        public bool Json { get; set; }
        public int MinConfidence { get; set; }
        public string? DataDir { get; set; }
        public string? Cookie { get; set; }
    }

    private static bool TryParseOptions(string[] args, out Options options, out string error)
    {
        options = new Options();
        error = "";

        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            switch (arg)
            {
                case "--json":
                    options.Json = true;
                    break;
                case "--min-confidence":
                    if (i + 1 >= args.Length || !int.TryParse(args[++i], out var min))
                    {
                        error = "--min-confidence requires an integer value.";
                        return false;
                    }
                    options.MinConfidence = min;
                    break;
                case "--data-dir":
                    if (i + 1 >= args.Length) { error = "--data-dir requires a path value."; return false; }
                    options.DataDir = args[++i];
                    break;
                case "--cookie":
                    if (i + 1 >= args.Length) { error = "--cookie requires a value."; return false; }
                    options.Cookie = args[++i];
                    break;
                default:
                    if (arg.StartsWith("--", StringComparison.Ordinal))
                    {
                        error = "Unknown option: " + arg;
                        return false;
                    }
                    options.Urls.Add(arg);
                    break;
            }
        }
        return true;
    }

    private static async Task<int> RunDetectAsync(string[] args)
    {
        if (!TryParseOptions(args, out var options, out var error) || options.Urls.Count == 0)
        {
            Console.Error.WriteLine(error.Length > 0 ? error : "URL required. Usage: TechDetect detect <url> [url...]");
            return 1;
        }
        return await RunAsync(options);
    }

    private static async Task<int> RunBatchAsync(string[] args)
    {
        if (!TryParseOptions(args, out var options, out var error) || options.Urls.Count == 0)
        {
            Console.Error.WriteLine(error.Length > 0 ? error : "URLs file required. Usage: TechDetect batch <file>");
            return 1;
        }

        var filePath = options.Urls[0];
        if (!File.Exists(filePath))
        {
            Console.Error.WriteLine("File not found: " + filePath);
            return 1;
        }

        var lines = File.ReadAllLines(filePath)
            .Select(line => line.Trim())
            .Where(line => line.Length > 0 && !line.StartsWith("#", StringComparison.Ordinal))
            .ToList();
        options.Urls.RemoveAt(0);
        options.Urls.InsertRange(0, lines);
        return await RunAsync(options);
    }

    private static async Task<int> RunAsync(Options options)
    {
        using var scanner = new WappalyzerScanner(options.DataDir);
        var jsonResults = new List<UrlTechnologiesResult>();

        foreach (var url in options.Urls)
        {
            var results = await scanner.AnalyzeAsync(url, options.Cookie);
            var technologies = results.Values
                .Where(t => t.Confidence >= options.MinConfidence)
                .OrderByDescending(t => t.Confidence)
                .ToList();

            if (options.Json)
            {
                jsonResults.Add(new UrlTechnologiesResult
                {
                    Url = url,
                    Technologies = technologies.Select(t => new DetectedTechnology
                    {
                        Name = t.Name,
                        Version = t.Version,
                        Confidence = t.Confidence,
                        Categories = t.Categories,
                        Groups = t.Groups
                    }).ToList()
                });
            }
            else
            {
                Console.WriteLine("Scanning: " + url);
                if (technologies.Count == 0)
                {
                    Console.WriteLine("  No technologies detected.");
                }
                foreach (var tech in technologies)
                {
                    var version = string.IsNullOrEmpty(tech.Version) ? "" : " v" + tech.Version;
                    Console.WriteLine("  - " + tech.Name + version + " (conf: " + tech.Confidence + "%) [" + string.Join(", ", tech.Categories) + "]");
                }
                Console.WriteLine();
            }
        }

        if (options.Json)
            Console.WriteLine(JsonSerializer.Serialize(jsonResults, CliJsonContext.Default.ListUrlTechnologiesResult));

        return 0;
    }

    private static void PrintUsage()
    {
        Console.WriteLine("TechDetect CLI - technology fingerprint prober");
        Console.WriteLine();
        Console.WriteLine("Usage:");
        Console.WriteLine("  TechDetect detect <url> [url...] [--json] [--min-confidence <0-100>] [--data-dir <path>] [--cookie <value>]");
        Console.WriteLine("  TechDetect batch <file> [--json] [--min-confidence <0-100>] [--data-dir <path>]");
        Console.WriteLine("  TechDetect --mcp [--transport stdio]   (MCP server over stdio for MCP clients)");
        Console.WriteLine("  TechDetect --version");
        Console.WriteLine("  TechDetect --help");
        Console.WriteLine();
        Console.WriteLine("Examples:");
        Console.WriteLine("  TechDetect detect https://example.com");
        Console.WriteLine("  TechDetect detect example.com --json --min-confidence 50");
        Console.WriteLine("  TechDetect batch urls.txt");
    }
}

public sealed class UrlTechnologiesResult
{
    public string Url { get; set; } = "";
    public List<DetectedTechnology> Technologies { get; set; } = new();
}

public sealed class DetectedTechnology
{
    public string Name { get; set; } = "";
    public string Version { get; set; } = "";
    public int Confidence { get; set; }
    public List<string> Categories { get; set; } = new();
    public List<string> Groups { get; set; } = new();
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, WriteIndented = true)]
[JsonSerializable(typeof(List<UrlTechnologiesResult>))]
[JsonSerializable(typeof(UrlTechnologiesResult))]
[JsonSerializable(typeof(CatalogInfo))]
public partial class CliJsonContext : JsonSerializerContext
{
}
