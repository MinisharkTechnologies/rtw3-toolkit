using System.Text.Json.Serialization;
using Rtw3.Server.Core;
namespace Rtw3.Server.Reflection;

public sealed class LiveGuns
{
    [JsonPropertyName("main")] public double Main { get; set; }
    [JsonPropertyName("secondary")] public double Secondary { get; set; }
    [JsonPropertyName("tertiary")] public double Tertiary { get; set; }
    [JsonPropertyName("secondaryCount")] public double SecondaryCount { get; set; }
    [JsonPropertyName("tertiaryCount")] public double TertiaryCount { get; set; }
}

public sealed class LiveAa
{
    [JsonPropertyName("light")] public double? Light { get; set; }
    [JsonPropertyName("medium")] public double? Medium { get; set; }
}

public sealed class LiveDesign
{
    [JsonPropertyName("className")] public string ClassName { get; set; } = "";
    [JsonPropertyName("speed")] public double Speed { get; set; }
    [JsonPropertyName("armour")] public Dictionary<string, double> Armour { get; set; } = new();
    [JsonPropertyName("guns")] public LiveGuns Guns { get; set; } = new();
    [JsonPropertyName("aa")] public LiveAa Aa { get; set; } = new();
}

public sealed class ReadDesignerResult
{
    [JsonPropertyName("ok")] public bool Ok { get; set; }
    [JsonPropertyName("connected")] public bool? Connected { get; set; }
    [JsonPropertyName("error")] public string? Error { get; set; }
    [JsonPropertyName("windowTitle")] public string? WindowTitle { get; set; }
    [JsonPropertyName("hwnd")] public int? Hwnd { get; set; }
    [JsonPropertyName("aaAvailable")] public bool? AaAvailable { get; set; }
    [JsonPropertyName("values")] public LiveDesign? Values { get; set; }
}

public sealed class ApplyGuns
{
    [JsonPropertyName("main")] public double Main { get; set; }
    [JsonPropertyName("secondary")] public double Secondary { get; set; }
    [JsonPropertyName("tertiary")] public double Tertiary { get; set; }
    [JsonPropertyName("secondaryCount")] public double SecondaryCount { get; set; }
    [JsonPropertyName("tertiaryCount")] public double TertiaryCount { get; set; }
}

public sealed class ApplyAa
{
    [JsonPropertyName("LAA")] public double LAA { get; set; }
    [JsonPropertyName("MAA")] public double MAA { get; set; }
}

public sealed class ApplyPayload
{
    [JsonPropertyName("className")] public string? ClassName { get; set; }
    [JsonPropertyName("speed")] public double Speed { get; set; }
    [JsonPropertyName("armour")] public Dictionary<string, double> Armour { get; set; } = new();
    [JsonPropertyName("guns")] public ApplyGuns Guns { get; set; } = new();
    [JsonPropertyName("aa")] public ApplyAa Aa { get; set; } = new();
}

public sealed class ApplyDesignerResult
{
    [JsonPropertyName("ok")] public bool Ok { get; set; }
    [JsonPropertyName("error")] public string? Error { get; set; }
    [JsonPropertyName("aaAvailable")] public bool? AaAvailable { get; set; }
    [JsonPropertyName("readback")] public LiveDesign? Readback { get; set; }
}

public sealed class VerificationEntry
{
    [JsonPropertyName("field")] public string Field { get; set; } = "";
    [JsonPropertyName("expected")] public object? Expected { get; set; }
    [JsonPropertyName("actual")] public object? Actual { get; set; }
    [JsonPropertyName("ok")] public bool Ok { get; set; }
}
