using AngleSharp;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using System.Text.Json;
using TechDetect.Core;
using TechDetect.Models;

namespace TechDetect.Analyzers;

public class DomAnalyzer
{
    private static IHtmlCollection<IElement>? SafeQuerySelectorAll(IDocument document, string selector)
    {
        try
        {
            return document.QuerySelectorAll(selector);
        }
        catch (DomException)
        {
            // seletor inválido → retorna vazio
            return null;
        }
    }
    public static MatchResult MatchDom(JsonElement domConfig, string html)
    {
        if (domConfig.ValueKind == JsonValueKind.Undefined || domConfig.ValueKind == JsonValueKind.Null)
            return Matcher.NoMatch;

        var parser = new HtmlParser();
        var document = parser.ParseDocument(html);

        // String: CSS selector
        if (domConfig.ValueKind == JsonValueKind.String)
        {
            var (cleanSelector, _, confidence) = Matcher.ParsePattern(domConfig.GetString()!);
            var elements = SafeQuerySelectorAll(document, cleanSelector);
            if (elements == null) return Matcher.NoMatch;

            return elements.Any() ? new MatchResult(true, "", confidence) : Matcher.NoMatch;
        }

        // Array: list of CSS selectors
        if (domConfig.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in domConfig.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.String) continue;
                var (cleanSelector, _, confidence) = Matcher.ParsePattern(item.GetString()!);
                var safeElements = SafeQuerySelectorAll(document, cleanSelector);
                if (safeElements != null && safeElements.Any())
                    return new MatchResult(true, "", confidence);
            }
            return Matcher.NoMatch;
        }

        // Object: { "selector": { "exists": "", "text": "regex", "attributes": { "src": "regex" } } }
        // An empty object ("selector": {}) just means the selector must exist.
        // With sub-checks, all of them must hold for the same element.
        // ("properties" needs a live DOM and cannot be evaluated statically.)
        if (domConfig.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in domConfig.EnumerateObject())
            {
                var selector = prop.Name;
                var subConfig = prop.Value;
                var elements = SafeQuerySelectorAll(document, selector);
                if (elements == null || !elements.Any()) continue;

                if (subConfig.ValueKind != JsonValueKind.Object)
                    return new MatchResult(true, "", 100);

                var subChecks = subConfig.EnumerateObject().ToList();
                if (subChecks.Count == 0)
                    return new MatchResult(true, "", 100);

                JsonElement? textPattern = null;
                JsonElement? attributes = null;
                foreach (var sub in subChecks)
                {
                    if (sub.Name == "text") textPattern = sub.Value;
                    else if (sub.Name == "attributes" && sub.Value.ValueKind == JsonValueKind.Object) attributes = sub.Value;
                }
                if (textPattern == null && attributes == null) continue;

                foreach (var el in elements)
                {
                    var version = "";
                    var confidence = 100;
                    var ok = true;
                    if (textPattern != null)
                    {
                        var res = Matcher.MatchPattern(textPattern.Value, el.TextContent);
                        if (!res.Matched) ok = false;
                        else { version = res.Version; confidence = res.Confidence; }
                    }
                    if (ok && attributes != null)
                    {
                        foreach (var attr in attributes.Value.EnumerateObject())
                        {
                            var attrVal = el.GetAttribute(attr.Name) ?? "";
                            var res = Matcher.MatchPattern(attr.Value, attrVal);
                            if (!res.Matched) { ok = false; break; }
                            version = res.Version;
                            confidence = res.Confidence;
                        }
                    }
                    if (ok) return new MatchResult(true, version, confidence);
                }
            }
        }

        return Matcher.NoMatch;
    }
}
