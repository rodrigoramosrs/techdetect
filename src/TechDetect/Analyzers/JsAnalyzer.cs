using System.Text.Json;
using System.Text.RegularExpressions;
using TechDetect.Core;
using TechDetect.Models;

namespace TechDetect.Analyzers;

public class JsAnalyzer
{
    public static List<JsContext> ExtractGlobals(string jsCode)
    {
        var contexts = new List<JsContext>();
        var globals = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var lowConfidence = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var classes = new List<string>();

        // Extract classList.add('...')
        var classMatches = Regex.Matches(jsCode, @"classList\.add\(['""]([^'""]+)['""]");
        foreach (Match m in classMatches) classes.Add(m.Groups[1].Value);

        // Patterns for global var declarations
        var patterns = new[]
        {
            @"(?:var|let|const)\s+([a-zA-Z_$][a-zA-Z0-9_$]*)\s*=\s*([^;]+)",
            @"window\.([a-zA-Z_$][a-zA-Z0-9_$]*)\s*=\s*([^;]+)",
            @"globalThis\.([a-zA-Z_$][a-zA-Z0-9_$]*)\s*=\s*([^;]+)",
        };

        foreach (var pat in patterns)
        {
            var matches = Regex.Matches(jsCode, pat);
            foreach (Match m in matches)
            {
                var name = m.Groups[1].Value;
                var val = m.Groups[2].Value.Trim();
                if (val.EndsWith(',')) val = val[..^1];
                globals[name] = val;
            }
        }

        // Direct global assignments (low confidence)
        var directMatches = Regex.Matches(jsCode, @"(?:^|[{;,])\s*([a-zA-Z_$][a-zA-Z0-9_$]*)\s*[=:]\s*([^;,}]+)");
        foreach (Match m in directMatches)
        {
            var name = m.Groups[1].Value;
            var val = m.Groups[2].Value.Trim();
            if (!globals.ContainsKey(name) && name.Length > 2)
                lowConfidence[name] = val;
        }

        contexts.Add(new JsContext { Dict = globals, LowDict = lowConfidence, Classes = classes });
        return contexts;
    }

    public static MatchResult MatchJs(JsonElement jsPatterns, List<JsContext> contexts)
    {
        if (jsPatterns.ValueKind != JsonValueKind.Object) return Matcher.NoMatch;

        foreach (var ctx in contexts)
        {
            // Merge low_dict into dict for matching (like Python version)
            var merged = new Dictionary<string, string>(ctx.Dict, StringComparer.OrdinalIgnoreCase);
            foreach (var kvp in ctx.LowDict)
                if (!merged.ContainsKey(kvp.Key)) merged[kvp.Key] = kvp.Value;

            var result = Matcher.MatchDict(jsPatterns, merged);
            if (result.Matched) return result;
        }
        return Matcher.NoMatch;
    }
}

public class JsContext
{
    public Dictionary<string, string> Dict { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> LowDict { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public List<string> Classes { get; set; } = new();
}
