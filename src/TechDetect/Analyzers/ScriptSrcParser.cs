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
}
