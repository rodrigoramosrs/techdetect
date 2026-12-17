using System.Text.Json.Serialization;
using TechDetect.Models;

namespace TechDetect.Core;

/// <summary>
/// Source-generated JSON metadata for the embedded catalog definitions,
/// so deserialization works under trimming and Native AOT (no reflection).
/// </summary>
[JsonSerializable(typeof(Dictionary<string, Technology>))]
[JsonSerializable(typeof(Dictionary<string, Category>))]
[JsonSerializable(typeof(Dictionary<string, Group>))]
public partial class TechDetectJsonContext : JsonSerializerContext
{
}
