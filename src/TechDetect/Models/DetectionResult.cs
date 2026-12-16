namespace TechDetect.Models;

public class DetectionResult
{
    public string Name { get; set; } = "";
    public string Version { get; set; } = "";
    public int Confidence { get; set; }
    public List<string> Categories { get; set; } = new();
    public List<string> Groups { get; set; } = new();
}
