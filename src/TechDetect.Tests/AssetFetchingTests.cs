
using System.Net;
using System.Net.Sockets;
using System.Text;
using TechDetect.Scanner;
using Xunit;

namespace TechDetect.Tests;

public class AssetFetchingTests
{
    private sealed class TempConfig : IDisposable
    {
        public TempConfig(string technologiesJson)
        {
            Dir = Path.Combine(Path.GetTempPath(), "techdetect-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Dir);
            File.WriteAllText(Path.Combine(Dir, "technologies.json"), technologiesJson);
            File.WriteAllText(Path.Combine(Dir, "categories.json"), """{"1":{"name":"Cat1","groups":[1]}}""");
            File.WriteAllText(Path.Combine(Dir, "groups.json"), """{"1":{"name":"Group1"}}""");
        }

        public string Dir { get; }

        public void Dispose()
        {
            try { Directory.Delete(Dir, recursive: true); } catch { }
        }
    }

    private sealed class TestServer : IDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly Dictionary<string, string> _routes;
        private readonly CancellationTokenSource _cts = new();

        public TestServer(Dictionary<string, string> routes)
        {
            _routes = routes;
            _listener.Start();
            Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            _ = Task.Run(AcceptLoopAsync);
        }

        public int Port { get; }

        private async Task AcceptLoopAsync()
        {
            while (!_cts.IsCancellationRequested)
            {
                TcpClient client;
                try { client = await _listener.AcceptTcpClientAsync(_cts.Token); }
                catch { break; }
                _ = Task.Run(() => HandleAsync(client));
            }
        }

        private async Task HandleAsync(TcpClient client)
        {
            using (client)
            {
                var stream = client.GetStream();
                using (var reader = new StreamReader(stream, Encoding.ASCII, leaveOpen: true))
                {
                    var requestLine = await reader.ReadLineAsync();
                    if (requestLine == null) return;
                    string? line;
                    while ((line = await reader.ReadLineAsync()) != null && line.Length > 0) { }
                    var parts = requestLine.Split(' ');
                    var path = parts.Length > 1 ? parts[1].Split('?')[0] : "/";
                    var found = _routes.TryGetValue(path, out var bodyText);
                    var body = Encoding.UTF8.GetBytes(found ? bodyText! : "not found");
                    var header = Encoding.ASCII.GetBytes(
                        "HTTP/1.1 " + (found ? "200 OK" : "404 Not Found") + "\r\n" +
                        "Content-Type: text/plain\r\n" +
                        "Content-Length: " + body.Length + "\r\n" +
                        "Connection: close\r\n\r\n");
                    await stream.WriteAsync(header);
                    await stream.WriteAsync(body);
                    await stream.FlushAsync();
                }
            }
        }

        public void Dispose()
        {
            _cts.Cancel();
            _listener.Stop();
            _cts.Dispose();
        }
    }

    [Fact]
    public async Task Scanner_FetchesExternalAssetsRobotsAndProbe()
    {
        using var cfg = new TempConfig("""
            {
              "ExternalScriptTech": { "cats": [1], "scripts": ["externalMagicLib"] },
              "ExternalJsGlobalTech": { "cats": [1], "js": { "externalGlobalMarker": "" } },
              "ExternalCssTech": { "cats": [1], "css": ["external-system"] },
              "ProbeTech": { "cats": [1], "probe": { "/probe-check": "probe-ok-123" } },
              "RobotsTech": { "cats": [1], "robots": ["fall-robots-path"] }
            }
            """);
        using var server = new TestServer(new Dictionary<string, string>
        {
            ["/"] = "<html><head><link rel='stylesheet' href='/site.css'></head><body><script src='/app.js'></script></body></html>",
            ["/app.js"] = "window.externalMagicLib = {}; var externalGlobalMarker = {};",
            ["/site.css"] = ".external-system{color:red}",
            ["/probe-check"] = "probe-ok-123",
            ["/robots.txt"] = "User-agent: *\nDisallow: /fall-robots-path/\n"
        });
        using var scanner = new WappalyzerScanner(cfg.Dir);

        var result = await scanner.AnalyzeAsync("http://127.0.0.1:" + server.Port + "/");

        Assert.Contains("ExternalScriptTech", result.Keys);
        Assert.Contains("ExternalJsGlobalTech", result.Keys);
        Assert.Contains("ExternalCssTech", result.Keys);
        Assert.Contains("ProbeTech", result.Keys);
        Assert.Contains("RobotsTech", result.Keys);
    }
}
