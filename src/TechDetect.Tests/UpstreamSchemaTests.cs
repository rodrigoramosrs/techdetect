
using System.Text.Json;
using TechDetect.Analyzers;
using TechDetect.Core;
using TechDetect.Scanner;
using Xunit;

namespace TechDetect.Tests;

public class UpstreamSchemaTests
{
    private sealed class TempConfig : IDisposable
    {
        public TempConfig(string technologiesJson)
        {
            Dir = Path.Combine(Path.GetTempPath(), "techdetect-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Dir);
            File.WriteAllText(Path.Combine(Dir, "technologies.json"), technologiesJson);
            File.WriteAllText(Path.Combine(Dir, "categories.json"),
                """{"1":{"name":"Cat1","groups":[1]},"2":{"name":"Cat2","groups":[1]},"5":{"name":"Cat5","groups":[1]},"6":{"name":"Cat6","groups":[1]}}""");
            File.WriteAllText(Path.Combine(Dir, "groups.json"), """{"1":{"name":"Group1"}}""");
            Analyzer = new HttpAnalyzer(new WappalyzerConfig(Dir));
        }

        public string Dir { get; }
        public HttpAnalyzer Analyzer { get; }

        public void Dispose()
        {
            try { Directory.Delete(Dir, recursive: true); } catch { }
        }
    }

    private static HttpResponseData Response(string html) => new()
    {
        Url = "https://example.test/",
        Text = html
    };

    [Fact]
    public void ScriptsOnlyTech_DetectedFromInlineScriptSource()
    {
        using var cfg = new TempConfig("""
            {
              "ScriptOnlyTech": { "cats": [1], "scripts": ["fallMagicLib"] },
              "PlainTech": { "cats": [1], "html": ["plain-marker"] }
            }
            """);

        var html = "<html><body><script>window.cfg={cdn:'cdn.fallMagicLib.example/x.js'};</script>plain-marker</body></html>";
        var result = cfg.Analyzer.Analyze(Response(html));

        Assert.Contains("ScriptOnlyTech", result.Keys);
        Assert.Contains("PlainTech", result.Keys);
    }

    [Fact]
    public void TextTech_DetectedFromVisibleText_NotFromScriptContent()
    {
        using var cfg = new TempConfig("""
            {
              "VisibleTextTech": { "cats": [1], "text": ["FallVisibleBrand"] },
              "ScriptOnlyTextTech": { "cats": [1], "text": ["FallScriptBrand"] }
            }
            """);

        var html = "<html><body><p>Powered by FallVisibleBrand</p><script>var x='FallScriptBrand';</script></body></html>";
        var result = cfg.Analyzer.Analyze(Response(html));

        Assert.Contains("VisibleTextTech", result.Keys);
        Assert.DoesNotContain("ScriptOnlyTextTech", result.Keys);
    }

    [Fact]
    public void CssTech_DetectedFromInlineStyle_NotFromMarkupClass()
    {
        using var cfg = new TempConfig("""
            {
              "CssTech": { "cats": [1], "css": ["fall-system"] },
              "MarkupOnlyCssTech": { "cats": [1], "css": ["ghost-system"] }
            }
            """);

        var html = "<html><head><style>.fall-system{color:red}</style></head><body><div class=\"ghost-system\"></div></body></html>";
        var result = cfg.Analyzer.Analyze(Response(html));

        Assert.Contains("CssTech", result.Keys);
        Assert.DoesNotContain("MarkupOnlyCssTech", result.Keys);
    }

    [Fact]
    public void RequiresAndRequiresCategory_AreEnforcedWithCascade()
    {
        using var cfg = new TempConfig("""
            {
              "ParentTech": { "cats": [1], "html": ["parent-marker"] },
              "ChildTech": { "cats": [5], "html": ["child-marker"], "requires": ["ParentTech"], "requiresCategory": [6] },
              "ShopTech": { "cats": [6], "html": ["shop-marker"] },
              "OrphanTech": { "cats": [5], "html": ["orphan-marker"], "requires": ["ParentTech"], "requiresCategory": [2] },
              "NeedyTech": { "cats": [1], "html": ["needy-marker"], "requires": ["NotDetectedTech"] },
              "NotDetectedTech": { "cats": [1], "html": ["absent-marker"] },
              "CascadeTech": { "cats": [1], "html": ["cascade-marker"], "requires": ["NeedyTech"] }
            }
            """);

        var html = "<html><body>parent-marker child-marker shop-marker orphan-marker needy-marker cascade-marker</body></html>";
        var result = cfg.Analyzer.Analyze(Response(html));

        Assert.Contains("ParentTech", result.Keys);
        Assert.Contains("ChildTech", result.Keys);
        Assert.Contains("ShopTech", result.Keys);
        Assert.DoesNotContain("OrphanTech", result.Keys);
        Assert.DoesNotContain("NeedyTech", result.Keys);
        Assert.DoesNotContain("CascadeTech", result.Keys);
        Assert.DoesNotContain("NotDetectedTech", result.Keys);
    }

    [Fact]
    public void Implies_TagsHonoredAndExpansionTransitive()
    {
        using var cfg = new TempConfig("""
            {
              "SourceTech": { "cats": [1], "html": ["source-marker"], "implies": ["ImpliedTech\\;confidence:42\\;version:3.2"] },
              "ImpliedTech": { "cats": [1], "implies": ["SecondLevelTech"] },
              "SecondLevelTech": { "cats": [1] }
            }
            """);

        var result = cfg.Analyzer.Analyze(Response("<html><body>source-marker</body></html>"));

        Assert.Contains("ImpliedTech", result.Keys);
        Assert.Equal(42, result["ImpliedTech"].Confidence);
        Assert.Equal("3.2", result["ImpliedTech"].Version);
        Assert.Contains("SecondLevelTech", result.Keys);
    }

    [Fact]
    public void DomAnalyzer_InvalidSelector_DoesNotThrow()
    {
        using var arrayDoc = JsonDocument.Parse("""["!!invalid!!", ".ok"]""");
        var arrayResult = DomAnalyzer.MatchDom(arrayDoc.RootElement.Clone(), "<div class='ok'></div>");
        Assert.True(arrayResult.Matched);

        using var objectDoc = JsonDocument.Parse("""{"!!bad!!":{"exists":""}}""");
        var objectResult = DomAnalyzer.MatchDom(objectDoc.RootElement.Clone(), "<div class='ok'></div>");
        Assert.False(objectResult.Matched);
    }

    [Fact]
    public void DomAnalyzer_EmptyObjectSelector_MeansExists()
    {
        using var doc = JsonDocument.Parse("""{"script.fall-schema":{}}""");
        var result = DomAnalyzer.MatchDom(doc.RootElement.Clone(), "<script class='fall-schema'></script>");

        Assert.True(result.Matched);
        Assert.Equal(100, result.Confidence);
    }

    [Fact]
    public void Matcher_CatastrophicPattern_TimesOutAsNoMatch()
    {
        var result = Matcher.SingleMatch("(a+)+$", new string('a', 30) + "b");

        Assert.False(result.Matched);
    }

    [Fact]
    public void EmbeddedData_ContainsUpdatedCatalog()
    {
        var config = WappalyzerConfig.LoadFromEmbedded();

        Assert.True(config.Technologies.Count >= 7700, $"Expected updated catalog, got {config.Technologies.Count}");
        Assert.True(config.Categories.Count >= 109, $"Expected updated categories, got {config.Categories.Count}");
    }
}
