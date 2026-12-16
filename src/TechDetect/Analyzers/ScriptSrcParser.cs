using System.Text.RegularExpressions;
using AngleSharp.Html.Parser;

namespace TechDetect.Analyzers;

public static class ScriptSrcParser
{
    private static readonly Regex UrlPattern = new(@"(?:https?:)?//[\w.-]{2,}\.[a-zA-Z]{2,63}(?:[^'""\s\n]+)?", RegexOptions.Compiled);

    public static List<string> Extract(string baseUrl, string html)
    {
        var parser = new HtmlParser();
        var doc = parser.ParseDocument(html);
        var results = new List<string>();
        var baseUri = new Uri(baseUrl);

        foreach (var script in doc.QuerySelectorAll("script"))
        {
            var src = script.GetAttribute("src");
            if (!string.IsNullOrEmpty(src))
            {
                if (Uri.TryCreate(baseUri, src, out var absUri))
                    results.Add(absUri.ToString());
            }
            else
            {
                var text = script.TextContent;
                var matches = UrlPattern.Matches(text);
                foreach (Match m in matches)
                {
                    var url = m.Value;
                    if (url.StartsWith("//"))
                        url = baseUri.Scheme + ":" + url;
                    results.Add(url);
                }
            }
        }
        return results;
    }

    public static List<string> ExtractScriptUrls(string baseUrl, string html)
    {
        return ExtractAssetUrls(baseUrl, html, "script", "src", null);
    }

    public static List<string> ExtractStylesheetUrls(string baseUrl, string html)
    {
        return ExtractAssetUrls(baseUrl, html, "link", "href", "stylesheet");
    }

    private static List<string> ExtractAssetUrls(string baseUrl, string html, string selector, string attribute, string? requiredRelToken)
    {
        var results = new List<string>();
        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var baseUri)) return results;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var parser = new HtmlParser();
        var doc = parser.ParseDocument(html);
        foreach (var element in doc.QuerySelectorAll(selector))
        {
            if (requiredRelToken != null)
            {
                var rel = element.GetAttribute("rel") ?? "";
                var isStylesheet = rel.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                    .Any(token => token.Equals(requiredRelToken, StringComparison.OrdinalIgnoreCase));
                if (!isStylesheet) continue;
            }
            var raw = element.GetAttribute(attribute);
            if (string.IsNullOrEmpty(raw)) continue;
            if (Uri.TryCreate(baseUri, raw, out var abs)
                && (abs.Scheme == Uri.UriSchemeHttp || abs.Scheme == Uri.UriSchemeHttps)
                && seen.Add(abs.ToString()))
                results.Add(abs.ToString());
        }
        return results;
    }
}
