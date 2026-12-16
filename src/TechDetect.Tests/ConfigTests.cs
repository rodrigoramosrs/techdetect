using TechDetect.Core;
using Xunit;

namespace TechDetect.Tests;

public class ConfigTests
{
    [Fact]
    public void LoadFromEmbeddedOrDisk_LoadsDefinitions()
    {
        var config = WappalyzerConfig.LoadFromEmbeddedOrDisk();

        Assert.True(config.Technologies.Count > 7000, "Expected the full technologies.json definitions to load");
        Assert.True(config.Categories.Count >= 100);
        Assert.True(config.Groups.Count >= 10);
        Assert.Contains(config.Technologies.Keys, key => string.Equals(key, "WordPress", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(config.Technologies.Keys, key => string.Equals(key, "nginx", StringComparison.OrdinalIgnoreCase));
    }
}
