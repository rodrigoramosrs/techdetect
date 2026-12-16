using System.Text.Json;
using System.Text.Json.Serialization;

namespace TechDetect.Models;

public class Technology
{
    [JsonPropertyName("cats")]
    public List<int> Categories { get; set; } = new();

    [JsonPropertyName("description")]
    public string Description { get; set; } = "";

    [JsonPropertyName("icon")]
    public string Icon { get; set; } = "";

    [JsonPropertyName("website")]
    public string Website { get; set; } = "";

    [JsonPropertyName("cpe")]
    public string Cpe { get; set; } = "";

    [JsonPropertyName("html")]
    public JsonElement Html { get; set; }

    [JsonPropertyName("scriptSrc")]
    public JsonElement ScriptSrc { get; set; }

    [JsonPropertyName("meta")]
    public JsonElement Meta { get; set; }

    [JsonPropertyName("headers")]
    public JsonElement Headers { get; set; }

    [JsonPropertyName("cookies")]
    public JsonElement Cookies { get; set; }

    [JsonPropertyName("js")]
    public JsonElement Js { get; set; }

    [JsonPropertyName("dom")]
    public JsonElement Dom { get; set; }

    [JsonPropertyName("url")]
    public JsonElement Url { get; set; }

    [JsonPropertyName("xhr")]
    public JsonElement Xhr { get; set; }

    [JsonPropertyName("dns")]
    public JsonElement Dns { get; set; }

    [JsonPropertyName("robots")]
    public JsonElement Robots { get; set; }

    [JsonPropertyName("certIssuer")]
    public JsonElement CertIssuer { get; set; }

    [JsonPropertyName("implies")]
    public JsonElement Implies { get; set; }

    [JsonPropertyName("requires")]
    public JsonElement Requires { get; set; }

    [JsonPropertyName("excludes")]
    public JsonElement Excludes { get; set; }

    [JsonPropertyName("scripts")]
    public JsonElement Scripts { get; set; }

    [JsonPropertyName("text")]
    public JsonElement Text { get; set; }

    [JsonPropertyName("css")]
    public JsonElement Css { get; set; }

    [JsonPropertyName("requiresCategory")]
    public List<int> RequiresCategory { get; set; } = new();

    [JsonPropertyName("probe")]
    public JsonElement Probe { get; set; }
}
