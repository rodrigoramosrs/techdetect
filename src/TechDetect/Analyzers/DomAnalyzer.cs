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
                if (document.QuerySelectorAll(cleanSelector).Any())
                    return new MatchResult(true, "", confidence);
            }
            return Matcher.NoMatch;
        }

        // Object: { "selector": { "exists": "", "text": "regex", "attributes": { "src": "regex" } } }
        if (domConfig.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in domConfig.EnumerateObject())
            {
                var selector = prop.Name;
                var subConfig = prop.Value;
                var elements = document.QuerySelectorAll(selector);
                if (!elements.Any()) continue;

                if (subConfig.ValueKind == JsonValueKind.Object)
                {
                    foreach (var sub in subConfig.EnumerateObject())
                    {
                        if (sub.Name == "exists")
                            return new MatchResult(true, "", 100);

                        if (sub.Name == "text")
                        {
                            foreach (var el in elements)
                            {
                                var text = el.TextContent;
                                var res = Matcher.MatchPattern(sub.Value, text);
                                if (res.Matched) return res;
                            }
                        }

                        if (sub.Name == "attributes" && sub.Value.ValueKind == JsonValueKind.Object)
                        {
                            foreach (var attr in sub.Value.EnumerateObject())
                            {
                                foreach (var el in elements)
                                {
                                    var attrVal = el.GetAttribute(attr.Name) ?? "";
                                    var res = Matcher.MatchPattern(attr.Value, attrVal);
                                    if (res.Matched) return res;
                                }
                            }
                        }
                    }
                }
            }
        }

        return Matcher.NoMatch;
    }
}
