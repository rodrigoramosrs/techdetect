# TechDetect

**English** · [Português (Brasil)](README.pt-BR.md) · [NuGet publishing](docs/nuget-publishing.md)

Technology fingerprint prober for .NET. TechDetect is a port of the Wappalyzer detection engine: it reads the official `technologies.json` definitions (plus `categories.json` and `groups.json`) and identifies a web target tech stack via static HTTP analysis - headers, HTML, cookies, meta tags, script sources, DOM selectors, JS globals, inline and referenced external script contents, visible text and inline/referenced stylesheet rules, plus bounded robots.txt and probe requests. No browser involved.

Available as a **library** (`TechDetect`) and as a **CLI** (`TechDetect.Cli`).

## Structure

| Project | Responsibility |
|---|---|
| `src/TechDetect` (library) | `Core` Config/Matcher/Requester, `Analyzers` (DOM/JS/Meta/ScriptSrc), `Scanner` orchestration, `Models` DTOs, `data/*.json` definitions |
| `src/TechDetect.Cli` | Command-line front end over the library |
| `src/TechDetect.Tests` | Unit tests (JSON definitions loading, pattern matching) |

## Library usage

```csharp
using TechDetect.Scanner;

using var scanner = new WappalyzerScanner(); // auto-loads data/technologies.json

var result = await scanner.AnalyzeAsync("https://example.com");

foreach (var tech in result.Values.OrderByDescending(t => t.Confidence))
{
    var version = string.IsNullOrEmpty(tech.Version) ? "" : $" v{tech.Version}";
    Console.WriteLine($"  - {tech.Name}{version} (conf: {tech.Confidence}%) [{string.Join(", ", tech.Categories)}]");
}
```

## CLI usage

```bash
dotnet run --project src/TechDetect.Cli -- detect https://example.com
dotnet run --project src/TechDetect.Cli -- detect example.com --json --min-confidence 50
dotnet run --project src/TechDetect.Cli -- batch urls.txt
```

Options: `--json` (machine-readable output), `--min-confidence <0-100>`, `--data-dir <path>` (folder with the JSON definitions), `--cookie <value>`.

## Detection data

The JSON definitions in `src/TechDetect/data` come from the public `enthec/webappanalyzer` maintenance fork of the Wappalyzer definitions (the official repository is no longer public), last merged at commit `64231c0` (2026-12-10; 7,728 technologies). To update them, replace the three files (`technologies.json`, `categories.json`, `groups.json`) and check schema compatibility with the engine. The library and CLI run on any platform and are Native AOT-compatible (the CLI sets `PublishAot`; publish per target OS with `dotnet publish -r <rid>`).

## NuGet

Install the library package:

```bash
dotnet add package TechDetect
```

Detection definitions (technologies.json, categories.json, groups.json) are embedded in the assembly - no data files needed next to the consumer executable. Pass a data directory to the scanner only to override with custom definitions.

## Build & test

```bash
dotnet build TechDetect.slnx
dotnet test TechDetect.slnx
```

## License

MIT - see `LICENSE`.
