using System.Text.Json;
using System.Text.RegularExpressions;
using TechDetect.Analyzers;
using TechDetect.Core;
using TechDetect.Models;

namespace TechDetect.Scanner;

public class HttpAnalyzer
{
    private readonly WappalyzerConfig _config;

    public HttpAnalyzer(WappalyzerConfig config)
    {
        _config = config;
    }

    public Dictionary<string, DetectionResult> Analyze(HttpResponseData response, string scanType = "full")
    {
        var soup = response.Text;
        var meta = MetaParser.Parse(soup);
        var scriptSrc = ScriptSrcParser.Extract(response.Url, soup);

        // Inline JS globals
        var jsContexts = new List<JsContext>();
        var parser = new AngleSharp.Html.Parser.HtmlParser();
        var doc = parser.ParseDocument(soup);
        foreach (var script in doc.QuerySelectorAll("script"))
        {
            if (string.IsNullOrEmpty(script.GetAttribute("src")))
            {
                var ctx = JsAnalyzer.ExtractGlobals(script.TextContent);
                jsContexts.AddRange(ctx);
            }
        }

        var result = new Dictionary<string, TechnologyMatch>(StringComparer.OrdinalIgnoreCase);

        foreach (var kvp in _config.Technologies)
        {
            var techName = kvp.Key;
            var tech = kvp.Value;
            bool detected = false;
            string version = "";
            int confidence = 0;

            // certIssuer (skip for now, requires SSL stream)
            // scriptSrc
            if (!detected && tech.ScriptSrc.ValueKind != JsonValueKind.Undefined)
            {
                var res = Matcher.MatchPattern(tech.ScriptSrc, scriptSrc);
                if (res.Matched) { detected = true; version = res.Version; confidence = res.Confidence; }
            }

            // dom
            if (!detected && tech.Dom.ValueKind != JsonValueKind.Undefined)
            {
                var res = DomAnalyzer.MatchDom(tech.Dom, soup);
                if (res.Matched) { detected = true; version = res.Version; confidence = res.Confidence; }
            }

            // meta
            if (!detected && tech.Meta.ValueKind != JsonValueKind.Undefined)
            {
                var res = Matcher.MatchDict(tech.Meta, meta);
                if (res.Matched) { detected = true; version = res.Version; confidence = res.Confidence; }
            }

            // xhr (treat like scriptSrc in HTTP mode)
            if (!detected && tech.Xhr.ValueKind != JsonValueKind.Undefined)
            {
                var res = Matcher.MatchPattern(tech.Xhr, scriptSrc);
                if (res.Matched) { detected = true; version = res.Version; confidence = res.Confidence; }
            }

            // html
            if (!detected && tech.Html.ValueKind != JsonValueKind.Undefined)
            {
                var res = Matcher.MatchPattern(tech.Html, soup);
                if (res.Matched) { detected = true; version = res.Version; confidence = res.Confidence; }
            }

            // js
            if (!detected && tech.Js.ValueKind != JsonValueKind.Undefined)
            {
                var res = JsAnalyzer.MatchJs(tech.Js, jsContexts);
                if (res.Matched) { detected = true; version = res.Version; confidence = res.Confidence; }
            }

            // cookies
            if (!detected && tech.Cookies.ValueKind != JsonValueKind.Undefined)
            {
                var res = Matcher.MatchDict(tech.Cookies, response.Cookies);
                if (res.Matched) { detected = true; version = res.Version; confidence = res.Confidence; }
            }

            // headers
            if (!detected && tech.Headers.ValueKind != JsonValueKind.Undefined)
            {
                var res = Matcher.MatchDict(tech.Headers, response.Headers);
                if (res.Matched) { detected = true; version = res.Version; confidence = res.Confidence; }
            }

            // url
            if (!detected && tech.Url.ValueKind != JsonValueKind.Undefined)
            {
                var res = Matcher.MatchPattern(tech.Url, response.Url);
                if (res.Matched) { detected = true; version = res.Version; confidence = res.Confidence; }
            }

            // dns (skip for now)
            // robots (skip for now)

            if (detected)
            {
                result[techName] = new TechnologyMatch
                {
                    Version = version,
                    Confidence = confidence,
                    Tech = tech
                };
            }
        }

        // Resolve implies / requires / excludes
        var final = new Dictionary<string, DetectionResult>(StringComparer.OrdinalIgnoreCase);

        foreach (var kvp in result)
        {
            var techName = kvp.Key;
            var match = kvp.Value;
            var tech = match.Tech;

            if (!final.ContainsKey(techName))
            {
                final[techName] = CreateResult(techName, match);
            }

            // Implies
            AddImplied(final, tech.Implies);

            // Requires (just track, don't enforce for now)
            // Excludes
            if (tech.Excludes.ValueKind != JsonValueKind.Undefined)
            {
                var excludes = ParseStringOrArray(tech.Excludes);
                foreach (var ex in excludes)
                    final.Remove(ex);
            }
        }

        return final;
    }

    private void AddImplied(Dictionary<string, DetectionResult> final, JsonElement implies)
    {
        var list = ParseStringOrArray(implies);
        foreach (var name in list)
        {
            if (final.ContainsKey(name)) continue;
            if (!_config.Technologies.TryGetValue(name, out var tech)) continue;
            final[name] = new DetectionResult
            {
                Name = name,
                Version = "",
                Confidence = 100,
                Categories = GetCategories(tech),
                Groups = GetGroups(tech)
            };
        }
    }

    private static List<string> ParseStringOrArray(JsonElement element)
    {
        var list = new List<string>();
        if (element.ValueKind == JsonValueKind.String)
            list.Add(element.GetString()!);
        else if (element.ValueKind == JsonValueKind.Array)
            foreach (var item in element.EnumerateArray())
                if (item.ValueKind == JsonValueKind.String)
                    list.Add(item.GetString()!);
        return list;
    }

    private DetectionResult CreateResult(string techName, TechnologyMatch match)
    {
        var tech = match.Tech;
        return new DetectionResult
        {
            Name = techName,
            Version = match.Version,
            Confidence = match.Confidence,
            Categories = GetCategories(tech),
            Groups = GetGroups(tech)
        };
    }

    private List<string> GetCategories(Technology tech)
    {
        var list = new List<string>();
        foreach (var catId in tech.Categories)
        {
            if (_config.Categories.TryGetValue(catId.ToString(), out var cat))
                list.Add(cat.Name);
        }
        return list;
    }

    private List<string> GetGroups(Technology tech)
    {
        var list = new List<string>();
        var groupSet = new HashSet<string>();
        foreach (var catId in tech.Categories)
        {
            if (!_config.Categories.TryGetValue(catId.ToString(), out var cat)) continue;
            foreach (var gId in cat.Groups)
            {
                if (_config.Groups.TryGetValue(gId.ToString(), out var grp))
                {
                    if (groupSet.Add(grp.Name))
                        list.Add(grp.Name);
                }
            }
        }
        return list;
    }
}

internal class TechnologyMatch
{
    public string Version { get; set; } = "";
    public int Confidence { get; set; }
    public required Technology Tech { get; set; }
}
