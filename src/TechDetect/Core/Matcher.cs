using System.Text.Json;
using System.Text.RegularExpressions;

namespace TechDetect.Core;

public readonly record struct MatchResult(bool Matched, string Version, int Confidence);

public static class Matcher
{
    public static MatchResult NoMatch => new(false, "", 0);

    // A pathological pattern must not hang a whole scan.
    private static readonly TimeSpan MatchTimeout = TimeSpan.FromSeconds(2);

    public static (string cleanRegex, string versionType, int confidence) ParsePattern(string pattern)
    {
        int confidence = 100;
        string cleanRegex = pattern;
        string versionType = "";

        // Extract confidence: \;confidence:50
        var confidenceMatch = Regex.Match(pattern, @"\\;confidence:(\d+)");
        if (confidenceMatch.Success)
        {
            confidence = int.Parse(confidenceMatch.Groups[1].Value);
            cleanRegex = cleanRegex.Replace(confidenceMatch.Groups[0].Value, "");
        }

        // Extract version: \;version:...
        var versionIdx = cleanRegex.IndexOf(@"\;version:", StringComparison.Ordinal);
        if (versionIdx >= 0)
        {
            versionType = cleanRegex[(versionIdx + @"\;version:".Length)..];
            cleanRegex = cleanRegex[..versionIdx];
        }

        return (cleanRegex, versionType, confidence);
    }

    private static string GroupOrLiteral(string option, Match match)
    {
        return Regex.Replace(option, @"\\(\d+)", m =>
        {
            if (int.TryParse(m.Groups[1].Value, out int groupNum))
            {
                try
                {
                    return match.Groups[groupNum].Value ?? "";
                }
                catch { return ""; }
            }
            return "";
        });
    }

    private static string GetVersion(Match match, string versionType)
    {
        if (string.IsNullOrEmpty(versionType)) return "";

        string version;

        if (versionType.Contains("?:")) // \1?:b  or  \1?a:b
        {
            int qIdx = versionType.IndexOf('?');
            string condition = versionType[..qIdx];
            string rest = versionType[(qIdx + 1)..];

            if (rest.Contains(':'))
            {
                var parts = rest.Split(':', 2);
                string truthy = parts[0];
                string falsy = parts[1];
                version = GroupOrLiteral(
                    string.IsNullOrEmpty(GroupOrLiteral(condition, match)) ? falsy : truthy,
                    match);
            }
            else
            {
                // \1?:b
                string fallback = rest[1..]; // remove leading :
                version = string.IsNullOrEmpty(GroupOrLiteral(condition, match))
                    ? GroupOrLiteral(fallback, match)
                    : "";
            }
        }
        else if (versionType.Contains('?') && versionType.Contains(':'))
        {
            int qIdx = versionType.IndexOf('?');
            string condition = versionType[..qIdx];
            string choices = versionType[(qIdx + 1)..];
            var parts = choices.Split(':', 2);
            version = GroupOrLiteral(
                string.IsNullOrEmpty(GroupOrLiteral(condition, match)) ? parts[1] : parts[0],
                match);
        }
        else
        {
            version = GroupOrLiteral(versionType, match);
        }

        if (!string.IsNullOrEmpty(version))
        {
            version = version.Replace("'", "").Replace("\"", "");
            version = Regex.Split(version, @"[\)\]\},]")[0];
        }

        return version;
    }

    public static MatchResult SingleMatch(string regex, string input)
    {
        var (cleanRegex, versionType, confidence) = ParsePattern(regex);

        try
        {
            var match = Regex.Match(input, cleanRegex, RegexOptions.IgnoreCase, MatchTimeout);
            if (match.Success)
            {
                return new MatchResult(true, GetVersion(match, versionType), confidence);
            }
        }
        catch (RegexMatchTimeoutException)
        {
            return NoMatch;
        }
        catch (RegexParseException)
        {
            // Try escaping problematic chars
            try
            {
                var match = Regex.Match(input, Regex.Escape(cleanRegex), RegexOptions.IgnoreCase, MatchTimeout);
                if (match.Success)
                    return new MatchResult(true, GetVersion(match, versionType), confidence);
            }
            catch { }
        }

        return NoMatch;
    }

    public static MatchResult MatchPattern(JsonElement pattern, string input)
    {
        if (pattern.ValueKind == JsonValueKind.String)
        {
            return SingleMatch(pattern.GetString()!, input);
        }
        if (pattern.ValueKind == JsonValueKind.Array)
        {
            bool bestMatch = false;
            string bestVersion = "";
            int bestConfidence = 0;

            foreach (var item in pattern.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.String) continue;
                var result = SingleMatch(item.GetString()!, input);
                if (result.Matched)
                {
                    if (result.Confidence > bestConfidence ||
                        (result.Confidence == bestConfidence && result.Version.Length > bestVersion.Length))
                    {
                        bestMatch = true;
                        bestVersion = result.Version;
                        bestConfidence = result.Confidence;
                    }
                }
            }
            return new MatchResult(bestMatch, bestVersion, bestConfidence);
        }
        return NoMatch;
    }

    public static MatchResult MatchPattern(JsonElement pattern, IEnumerable<string> inputs)
    {
        bool bestMatch = false;
        string bestVersion = "";
        int bestConfidence = 0;

        foreach (var input in inputs)
        {
            var result = MatchPattern(pattern, input);
            if (result.Matched)
            {
                if (result.Confidence > bestConfidence ||
                    (result.Confidence == bestConfidence && result.Version.Length > bestVersion.Length))
                {
                    bestMatch = true;
                    bestVersion = result.Version;
                    bestConfidence = result.Confidence;
                }
            }
        }
        return new MatchResult(bestMatch, bestVersion, bestConfidence);
    }

    public static MatchResult MatchDict(JsonElement patternDict, Dictionary<string, string> responseDict)
    {
        if (patternDict.ValueKind != JsonValueKind.Object) return NoMatch;

        foreach (var prop in patternDict.EnumerateObject())
        {
            if (responseDict.TryGetValue(prop.Name, out var value))
            {
                var result = MatchPattern(prop.Value, value);
                if (result.Matched) return result;
            }
        }
        return NoMatch;
    }

    public static MatchResult MatchDict(JsonElement patternDict, Dictionary<string, List<string>> responseDict)
    {
        if (patternDict.ValueKind != JsonValueKind.Object) return NoMatch;

        foreach (var prop in patternDict.EnumerateObject())
        {
            if (responseDict.TryGetValue(prop.Name, out var values))
            {
                foreach (var value in values)
                {
                    var result = MatchPattern(prop.Value, value);
                    if (result.Matched) return result;
                }
            }
        }
        return NoMatch;
    }
}
