using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using AngleSharp.Dom;
using AngleSharp.Html.Dom;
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

        // JS globals, script contents ("scripts") and stylesheet rules ("css")
        // from inline <script>/<style> plus external contents fetched by the
        // scanner into the response. External files referenced by the page
        // are fetched (bounded) by the scanner; direct analyzer use stays
        // inline-only.
        var jsContexts = new List<JsContext>();
        var scriptContents = new List<string>();
        var cssTexts = new List<string>();
        var parser = new AngleSharp.Html.Parser.HtmlParser();
        var doc = parser.ParseDocument(soup);
        foreach (var script in doc.QuerySelectorAll("script"))
        {
            if (string.IsNullOrEmpty(script.GetAttribute("src")))
            {
                var ctx = JsAnalyzer.ExtractGlobals(script.TextContent);
                jsContexts.AddRange(ctx);
                scriptContents.Add(script.TextContent);
            }
        }
        foreach (var externalScript in response.ExternalScripts)
        {
            jsContexts.AddRange(JsAnalyzer.ExtractGlobals(externalScript));
            scriptContents.Add(externalScript);
        }
        foreach (var style in doc.QuerySelectorAll("style"))
            cssTexts.Add(style.TextContent);
        cssTexts.AddRange(response.ExternalStylesheets);
        var xhrInputs = scriptSrc.Concat(scriptContents).ToList();
        var visibleText = ExtractVisibleText(doc);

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

            // xhr (static approximation: script URLs + script contents, where
            // fetch/XHR call URLs appear as strings)
            if (!detected && tech.Xhr.ValueKind != JsonValueKind.Undefined)
            {
                var res = Matcher.MatchPattern(tech.Xhr, xhrInputs);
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

            // scripts (inline JavaScript source code)
            if (!detected && tech.Scripts.ValueKind != JsonValueKind.Undefined)
            {
                var res = Matcher.MatchPattern(tech.Scripts, scriptContents);
                if (res.Matched) { detected = true; version = res.Version; confidence = res.Confidence; }
            }

            // text (visible text, script/style excluded)
            if (!detected && tech.Text.ValueKind != JsonValueKind.Undefined)
            {
                var res = Matcher.MatchPattern(tech.Text, visibleText);
                if (res.Matched) { detected = true; version = res.Version; confidence = res.Confidence; }
            }

            // css (inline stylesheet rules)
            if (!detected && tech.Css.ValueKind != JsonValueKind.Undefined)
            {
                var res = Matcher.MatchPattern(tech.Css, cssTexts);
                if (res.Matched) { detected = true; version = res.Version; confidence = res.Confidence; }
            }

            // robots (robots.txt content, fetched by the scanner when needed)
            if (!detected && tech.Robots.ValueKind != JsonValueKind.Undefined && response.RobotsText.Length > 0)
            {
                var res = Matcher.MatchPattern(tech.Robots, response.RobotsText);
                if (res.Matched) { detected = true; version = res.Version; confidence = res.Confidence; }
            }

            // dns (skip for now)
            // probe (handled by the scanner, which can issue the extra requests)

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

        // Resolve implies / excludes / requires / requiresCategory
        var final = new Dictionary<string, DetectionResult>(StringComparer.OrdinalIgnoreCase);

        foreach (var kvp in result)
        {
            if (!final.ContainsKey(kvp.Key))
                final[kvp.Key] = CreateResult(kvp.Key, kvp.Value);
        }

        ExpandImplies(final);
        ApplyExcludes(final);
        EnforceRequires(final);

        return final;
    }

    private static readonly string TagSeparator = new string(new[] { (char)92, ';' });

    private void ExpandImplies(Dictionary<string, DetectionResult> final)
    {
        var processed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var queue = new Queue<string>(final.Keys);
        while (queue.Count > 0)
        {
            var name = queue.Dequeue();
            if (!processed.Add(name)) continue;
            if (!TryGetTech(name, out _, out var tech)) continue;
            foreach (var (target, confidence, version) in ParseTagged(tech.Implies))
            {
                if (final.ContainsKey(target)) continue;
                if (!TryGetTech(target, out var canonical, out var impliedTech)) continue;
                final[canonical] = new DetectionResult
                {
                    Name = canonical,
                    Version = version,
                    Confidence = confidence,
                    Categories = GetCategories(impliedTech),
                    Groups = GetGroups(impliedTech)
                };
                queue.Enqueue(canonical);
            }
        }
    }

    private void ApplyExcludes(Dictionary<string, DetectionResult> final)
    {
        foreach (var name in final.Keys.ToList())
        {
            if (!TryGetTech(name, out _, out var tech)) continue;
            foreach (var (excluded, _, _) in ParseTagged(tech.Excludes))
                final.Remove(excluded);
        }
    }

    // Upstream semantics: a tech with "requires" only counts when every required
    // tech was identified, and "requiresCategory" needs another identified tech
    // in that category. Iterate to a fixpoint so removals cascade.
    private void EnforceRequires(Dictionary<string, DetectionResult> final)
    {
        var changed = true;
        while (changed)
        {
            changed = false;
            foreach (var name in final.Keys.ToList())
            {
                if (!TryGetTech(name, out _, out var tech)) continue;
                var satisfied = true;
                foreach (var required in ParseStringOrArray(tech.Requires).Select(n => n.Split(TagSeparator)[0].Trim()))
                {
                    if (required.Length == 0 || required.Equals(name, StringComparison.OrdinalIgnoreCase)) continue;
                    if (!final.ContainsKey(required)) { satisfied = false; break; }
                }
                if (satisfied && tech.RequiresCategory.Count > 0)
                {
                    satisfied = final.Keys.Any(other =>
                        !other.Equals(name, StringComparison.OrdinalIgnoreCase) &&
                        TryGetTech(other, out _, out var otherTech) &&
                        otherTech.Categories.Any(c => tech.RequiresCategory.Contains(c)));
                }
                if (!satisfied)
                {
                    final.Remove(name);
                    changed = true;
                }
            }
        }
    }

    private bool TryGetTech(string name, out string canonicalName, out Technology tech)
    {
        if (_config.Technologies.TryGetValue(name, out var exact))
        {
            canonicalName = name;
            tech = exact;
            return true;
        }
        foreach (var key in _config.Technologies.Keys)
            if (string.Equals(key, name, StringComparison.OrdinalIgnoreCase))
            {
                canonicalName = key;
                tech = _config.Technologies[key];
                return true;
            }
        canonicalName = "";
        tech = null!;
        return false;
    }

    // Entries may carry tags after "\;": name<TAGSEP>confidence:50<TAGSEP>version:1.2
    private static IEnumerable<(string Name, int Confidence, string Version)> ParseTagged(JsonElement element)
    {
        foreach (var raw in ParseStringOrArray(element))
        {
            var parts = raw.Split(TagSeparator);
            var name = parts[0].Trim();
            if (name.Length == 0) continue;
            var confidence = 100;
            var version = "";
            foreach (var tag in parts.Skip(1))
            {
                var kv = tag.Split(':', 2);
                if (kv.Length != 2) continue;
                if (kv[0].Trim().Equals("confidence", StringComparison.OrdinalIgnoreCase)
                    && int.TryParse(kv[1].Trim(), out var parsedConfidence))
                    confidence = parsedConfidence;
                else if (kv[0].Trim().Equals("version", StringComparison.OrdinalIgnoreCase))
                    version = kv[1].Trim().Trim('\'', '"');
            }
            yield return (name, confidence, version);
        }
    }

    private static string ExtractVisibleText(IHtmlDocument doc)
    {
        var body = doc.Body;
        if (body == null) return "";
        var sb = new StringBuilder();
        AppendVisibleText(body, sb);
        return sb.ToString();
    }

    private static void AppendVisibleText(INode node, StringBuilder sb)
    {
        foreach (var child in node.ChildNodes)
        {
            if (child is IElement element &&
                (element.TagName.Equals("SCRIPT", StringComparison.OrdinalIgnoreCase)
                 || element.TagName.Equals("STYLE", StringComparison.OrdinalIgnoreCase)))
                continue;
            if (child is IText textNode)
            {
                sb.Append(textNode.Data);
                sb.Append(' ');
            }
            else
            {
                AppendVisibleText(child, sb);
            }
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
        return MakeResult(techName, match.Tech, match.Version, match.Confidence);
    }

    internal DetectionResult MakeResult(string techName, Technology tech, string version, int confidence)
    {
        return new DetectionResult
        {
            Name = techName,
            Version = version,
            Confidence = confidence,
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
