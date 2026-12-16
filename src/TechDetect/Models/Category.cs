using System.Text.Json.Serialization;

namespace TechDetect.Models;

public class Category
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    [JsonPropertyName("groups")]
    public List<int> Groups { get; set; } = new();
}
