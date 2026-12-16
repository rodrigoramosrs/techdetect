using System.Text.Json.Serialization;

namespace TechDetect.Models;

public class Group
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = "";
}
