using System.Text.Json;
using TechDetect.Models;

namespace TechDetect.Core;

public class WappalyzerConfig
{
    public Dictionary<string, Technology> Technologies { get; }
    public Dictionary<string, Category> Categories { get; }
    public Dictionary<string, Group> Groups { get; }

    public WappalyzerConfig(string dataDirectory)
    {
        var techPath = Path.Combine(dataDirectory, "technologies.json");
        var catPath = Path.Combine(dataDirectory, "categories.json");
        var groupPath = Path.Combine(dataDirectory, "groups.json");

        Technologies = JsonSerializer.Deserialize<Dictionary<string, Technology>>(
            File.ReadAllText(techPath)) ?? new();

        Categories = JsonSerializer.Deserialize<Dictionary<string, Category>>(
            File.ReadAllText(catPath)) ?? new();

        Groups = JsonSerializer.Deserialize<Dictionary<string, Group>>(
            File.ReadAllText(groupPath)) ?? new();
    }

    public static WappalyzerConfig LoadFromEmbeddedOrDisk(string? dataDirectory = null)
    {
        dataDirectory ??= Path.Combine(AppContext.BaseDirectory, "data");
        return new WappalyzerConfig(dataDirectory);
    }
}
