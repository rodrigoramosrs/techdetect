using AngleSharp.Html.Parser;

namespace TechDetect.Analyzers;

public static class MetaParser
{
    public static Dictionary<string, List<string>> Parse(string html)
    {
        var parser = new HtmlParser();
        var doc = parser.ParseDocument(html);
        var meta = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

        foreach (var tag in doc.QuerySelectorAll("meta"))
        {
            var key = tag.GetAttribute("name") ?? tag.GetAttribute("property");
            var value = tag.GetAttribute("content");
            if (string.IsNullOrEmpty(key) || string.IsNullOrEmpty(value)) continue;

            if (!meta.TryGetValue(key, out var list))
            {
                list = new List<string>();
                meta[key] = list;
            }
            list.Add(value);
        }
        return meta;
    }
}
