# TechDetect

[![Sponsor](https://img.shields.io/badge/Sponsor-%E2%9D%A4-ea4aaa?style=for-the-badge)](https://github.com/sponsors/rodrigoramosrs)

**Português (Brasil)** · [English](README.md)

Sonda de fingerprint de tecnologia para .NET. O TechDetect é um port do motor de detecção do Wappalyzer: lê as definições oficiais `technologies.json` (mais `categories.json` e `groups.json`) e identifica a stack de tecnologia de um alvo web por análise HTTP estática - headers, HTML, cookies, meta tags, fontes de script, seletores DOM, variáveis JS globais, conteúdo de scripts inline e externos referenciados, texto visível e regras de estilos inline/referenciados, além de requisições limitadas a robots.txt e probes. Sem navegador envolvido.

Disponível como **biblioteca** (`TechDetect`) e como **CLI** (`TechDetect.Cli`).

## Estrutura

| Projeto | Responsabilidade |
|---|---|
| `src/TechDetect` (biblioteca) | `Core` Config/Matcher/Requester, `Analyzers` (DOM/JS/Meta/ScriptSrc), orquestração `Scanner`, DTOs `Models`, definições `data/*.json` |
| `src/TechDetect.Cli` | Front end de linha de comando sobre a biblioteca |
| `src/TechDetect.Tests` | Testes unitários (carregamento das definições JSON, matching de padrões) |

## Uso da biblioteca

```csharp
using TechDetect.Scanner;

using var scanner = new WappalyzerScanner(); // carrega os dados embutidos na assembly

var result = await scanner.AnalyzeAsync("https://example.com");

foreach (var tech in result.Values.OrderByDescending(t => t.Confidence))
{
    var version = string.IsNullOrEmpty(tech.Version) ? "" : $" v{tech.Version}";
    Console.WriteLine($"  - {tech.Name}{version} (conf: {tech.Confidence}%) [{string.Join(", ", tech.Categories)}]");
}
```

## Uso da CLI

```bash
dotnet run --project src/TechDetect.Cli -- detect https://example.com
dotnet run --project src/TechDetect.Cli -- detect example.com --json --min-confidence 50
dotnet run --project src/TechDetect.Cli -- batch urls.txt
```

Opções: `--json` (saída legível por máquina), `--min-confidence <0-100>`, `--data-dir <caminho>` (pasta com as definições JSON), `--cookie <valor>`.

## NuGet

Instale o pacote da biblioteca:

```bash
dotnet add package TechDetect
```

As definições de detecção (`technologies.json`, `categories.json`, `groups.json`) estão **embutidas na assembly** - nenhum arquivo de dados é necessário ao lado do executável do consumidor. Passe um diretório de dados ao scanner apenas para sobrescrever com definições customizadas. Status da publicação e passo a passo: [docs/nuget-publishing.pt-BR.md](docs/nuget-publishing.pt-BR.md).

## Servidor MCP

A CLI também roda como servidor MCP (Model Context Protocol) direto via stdio - sem configuração extra, é o mesmo binário que clientes MCP lançam:

```bash
TechDetect --mcp
```

Tools: `detect_technology` (uma URL), `detect_many` (lote) e `get_catalog_info` (estatísticas do catálogo). Os logs vão para stderr; stdout é só protocolo.

Claude Desktop (`claude_desktop_config.json`):

```json
{
  "mcpServers": {
    "techdetect": {
      "command": "C:/path/to/TechDetect.Cli.exe",
      "args": ["--mcp"]
    }
  }
}
```

VS Code (`.vscode/mcp.json`):

```json
{
  "servers": {
    "techdetect": {
      "type": "stdio",
      "command": "C:/path/to/TechDetect.Cli.exe",
      "args": ["--mcp"]
    }
  }
}
```

## Dados de detecção

As definições JSON em `src/TechDetect/data` vêm do fork público de manutenção `enthec/webappanalyzer` das definições do Wappalyzer (o repositório oficial não é mais público), mescladas por último na commit `64231c0` (2026-12-10; 7.728 tecnologias). Para atualizá-las, substitua os três arquivos (`technologies.json`, `categories.json`, `groups.json`) e confira a compatibilidade de schema com o motor. A biblioteca e a CLI rodam em qualquer plataforma e são compatíveis com Native AOT (a CLI define `PublishAot`; publique por SO-alvo com `dotnet publish -r <rid>`).

## Build e testes

```bash
dotnet build TechDetect.slnx
dotnet test TechDetect.slnx
```

## Licença

MIT - veja `LICENSE`.

## Créditos e fonte dos dados

> **As definições de tecnologia incluídas neste projeto (`technologies.json`, `categories.json`, `groups.json`) são do projeto [enthec/webappanalyzer](https://github.com/enthec/webappanalyzer)** - o fork público de manutenção das definições do Wappalyzer (GPL-3.0).

Agradecimento especial aos mantenedores e contribuidores do enthec por manterem este catálogo atualizado - o TechDetect não existiria sem esse trabalho. Se este projeto for útil para você, apoie o upstream também: favorite o repositório, reporte ou corrija definições e contribua em https://github.com/enthec/webappanalyzer.

E, se quiser apoiar o TechDetect em si, considere patrocinar via [GitHub Sponsors](https://github.com/sponsors/rodrigoramosrs) - isso ajuda a manter as atualizações do catálogo e as releases em andamento.
