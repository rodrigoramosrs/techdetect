using TechDetect.Core;
using Xunit;

namespace TechDetect.Tests;

public class MatcherTests
{
    [Fact]
    public void ParsePattern_ExtractsConfidence()
    {
        var (cleanRegex, versionType, confidence) = Matcher.ParsePattern(@"nginx\;confidence:80");

        Assert.Equal("nginx", cleanRegex);
        Assert.Equal("", versionType);
        Assert.Equal(80, confidence);
    }

    [Fact]
    public void ParsePattern_ExtractsVersionTemplate()
    {
        var (cleanRegex, versionType, confidence) = Matcher.ParsePattern(@"nginx/(\d+\.\d+)\;version:\1");

        Assert.Equal(@"nginx/(\d+\.\d+)", cleanRegex);
        Assert.Equal(@"\1", versionType);
        Assert.Equal(100, confidence);
    }

    [Fact]
    public void SingleMatch_MatchesAndExtractsVersion()
    {
        var result = Matcher.SingleMatch(@"nginx/(\d+\.\d+)\;version:\1", "nginx/1.24.0");

        Assert.True(result.Matched);
        Assert.Equal("1.24", result.Version);
        Assert.Equal(100, result.Confidence);
    }

    [Fact]
    public void SingleMatch_AppliesConfidenceModifier()
    {
        var result = Matcher.SingleMatch(@"php\;confidence:50", "php");

        Assert.True(result.Matched);
        Assert.Equal(50, result.Confidence);
    }

    [Fact]
    public void SingleMatch_NoMatchReturnsFalse()
    {
        var result = Matcher.SingleMatch("wordpress", "hello world");

        Assert.False(result.Matched);
    }

    [Fact]
    public void SingleMatch_IsCaseInsensitive()
    {
        var result = Matcher.SingleMatch("wordpress", "Powered by WordPress");

        Assert.True(result.Matched);
    }
}
