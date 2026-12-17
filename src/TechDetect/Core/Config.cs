using System.Reflection;
using System.Text.Json;
using TechDetect.Models;

namespace TechDetect.Core;

public class WappalyzerConfig
{
    public Dictionary<string, Technology> Technologies { get; }
    public Dictionary<string, Category> Categories { get; }
    public Dictionary<string, Group> Groups { get; }

    public WappalyzerConfig(string dataDirectory)
        : this(
            File.ReadAllText(Path.Combine(dataDirectory, "technologies.json")),
            File.ReadAllText(Path.Combine(dataDirectory, "categories.json")),
            File.ReadAllText(Path.Combine(dataDirectory, "groups.json")))
    {
    }

    private WappalyzerConfig(string technologiesJson, string categoriesJson, string groupsJson)
    {
        Technologies = JsonSerializer.Deserialize(technologiesJson, TechDetectJsonContext.Default.DictionaryStringTechnology) ?? new();
        Categories = JsonSerializer.Deserialize(categoriesJson, TechDetectJsonContext.Default.DictionaryStringCategory) ?? new();
        Groups = JsonSerializer.Deserialize(groupsJson, TechDetectJsonContext.Default.DictionaryStringGroup) ?? new();
    }

    /// <summary>
    /// Loads the bundled definitions embedded in this assembly
    /// (TechDetect.data.*.json). This is what makes the NuGet package work
    /// in consumers without any data/ folder next to their executable.
    /// </summary>
    public static WappalyzerConfig LoadFromEmbedded()
    {
        var asm = typeof(WappalyzerConfig).Assembly;
        return new WappalyzerConfig(
            ReadEmbeddedResource(asm, "TechDetect.data.technologies.json"),
            ReadEmbeddedResource(asm, "TechDetect.data.categories.json"),
            ReadEmbeddedResource(asm, "TechDetect.data.groups.json"));
    }

    private static string ReadEmbeddedResource(Assembly asm, string name)
    {
        using var stream = asm.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"Embedded resource not found: {name}");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    /// <summary>
    /// With an explicit <paramref name="dataDirectory"/>, loads from disk
    /// (CLI --data-dir semantics). Without one, prefers the embedded
    /// definitions and falls back to data/ next to the executable.
    /// </summary>
    public static WappalyzerConfig LoadFromEmbeddedOrDisk(string? dataDirectory = null)
    {
        if (dataDirectory != null)
            return new WappalyzerConfig(dataDirectory);

        try
        {
            return LoadFromEmbedded();
        }
        catch (Exception)
        {
            return new WappalyzerConfig(Path.Combine(AppContext.BaseDirectory, "data"));
        }
    }
}
