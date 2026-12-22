using System.Text.Json.Serialization;
namespace Rtw3.Server.Core;

public class GunsInput
{
    [JsonPropertyName("main")] public double? Main { get; set; }
    [JsonPropertyName("secondary")] public double? Secondary { get; set; }
    [JsonPropertyName("tertiary")] public double? Tertiary { get; set; }
    [JsonPropertyName("secondaryCount")] public double? SecondaryCount { get; set; }
    [JsonPropertyName("tertiaryCount")] public double? TertiaryCount { get; set; }
}

public class AaGroupInput
{
    [JsonPropertyName("mounts")] public double? Mounts { get; set; }
    [JsonPropertyName("barrels")] public double? Barrels { get; set; }
}

public class AaCalibreInput
{
    [JsonPropertyName("mm")] public double? Mm { get; set; }
    [JsonPropertyName("groups")] public List<AaGroupInput>? Groups { get; set; }
}

public class AaOverride
{
    [JsonPropertyName("light")] public double? Light { get; set; }
    [JsonPropertyName("medium")] public double? Medium { get; set; }
}

public class ResolveInput
{
    [JsonPropertyName("mode")] public string? Mode { get; set; }
    [JsonPropertyName("className")] public string? ClassName { get; set; }
    [JsonPropertyName("speed")] public double? Speed { get; set; }
    [JsonPropertyName("armour")] public Dictionary<string, double?>? Armour { get; set; }
    [JsonPropertyName("guns")] public GunsInput? Guns { get; set; }
    [JsonPropertyName("aa")] public List<AaCalibreInput>? Aa { get; set; }
    [JsonPropertyName("aaOverride")] public AaOverride? AaOverride { get; set; }
}

/// <summary>Wire shape accepted by /api/compile and /api/save: only the base design file name.</summary>
public class CompileRequest : ResolveInput
{
    [JsonPropertyName("baseFile")] public string BaseFile { get; set; } = "";
}

/// <summary>Internal compile input; BaseText is filled from the game data folder and never travels over HTTP.</summary>
public class CompileInput : CompileRequest
{
    [JsonIgnore] public string BaseText { get; set; } = "";
}

public sealed record CountDefaults(double? SecondaryCount = null, double? TertiaryCount = null);

public sealed class QuantLogEntry
{
    [JsonPropertyName("key")] public string Key { get; set; } = "";
    [JsonPropertyName("label")] public string Label { get; set; } = "";
    [JsonPropertyName("requested")] public double Requested { get; set; }
    [JsonPropertyName("realised")] public double Realised { get; set; }
    [JsonPropertyName("unit")] public string Unit { get; set; } = "";
    [JsonPropertyName("delta")] public double Delta { get; set; }
    [JsonPropertyName("clamped")] public bool Clamped { get; set; }
}

public sealed class CompiledGuns
{
    [JsonPropertyName("main")] public double Main { get; set; }
    [JsonPropertyName("secondary")] public double Secondary { get; set; }
    [JsonPropertyName("tertiary")] public double Tertiary { get; set; }
    [JsonPropertyName("secondaryCount")] public double SecondaryCount { get; set; }
    [JsonPropertyName("tertiaryCount")] public double TertiaryCount { get; set; }
}

public sealed class CompiledAa
{
    [JsonPropertyName("LAA")] public double LAA { get; set; }
    [JsonPropertyName("MAA")] public double MAA { get; set; }
}

public sealed class CompileValues
{
    [JsonPropertyName("speed")] public double Speed { get; set; }
    [JsonPropertyName("armour")] public Dictionary<string, double> Armour { get; set; } = new();
    [JsonPropertyName("guns")] public CompiledGuns Guns { get; set; } = new();
    [JsonPropertyName("aa")] public CompiledAa Aa { get; set; } = new();
}

public sealed class AaEntryResult
{
    [JsonPropertyName("mm")] public double Mm { get; set; }
    [JsonPropertyName("band")] public string? Band { get; set; }
    [JsonPropertyName("barrels")] public double Barrels { get; set; }
    [JsonPropertyName("mounts")] public double Mounts { get; set; }
    [JsonPropertyName("groups")] public List<AaGroupInput> Groups { get; set; } = new();
}

public sealed class AaResult
{
    [JsonPropertyName("ok")] public bool Ok { get; set; }
    [JsonPropertyName("errors")] public List<string> Errors { get; set; } = new();
    [JsonPropertyName("entries")] public List<AaEntryResult> Entries { get; set; } = new();
    [JsonPropertyName("lightBarrels")] public double LightBarrels { get; set; }
    [JsonPropertyName("mediumBarrels")] public double MediumBarrels { get; set; }
    [JsonPropertyName("LAA")] public double LAA { get; set; }
    [JsonPropertyName("MAA")] public double MAA { get; set; }
}

public sealed class ResolveResult
{
    [JsonPropertyName("ok")] public bool Ok { get; set; }
    [JsonPropertyName("errors")] public List<string> Errors { get; set; } = new();
    [JsonPropertyName("warnings")] public List<string> Warnings { get; set; } = new();
    [JsonPropertyName("logs")] public List<QuantLogEntry> Logs { get; set; } = new();
    [JsonPropertyName("aa")] public AaResult Aa { get; set; } = new();
    [JsonPropertyName("values")] public CompileValues? Values { get; set; }
}

public sealed class FieldChange
{
    [JsonPropertyName("section")] public string Section { get; set; } = "";
    [JsonPropertyName("key")] public string Key { get; set; } = "";
    [JsonPropertyName("from")] public string? From { get; set; }
    [JsonPropertyName("to")] public string To { get; set; } = "";
}

public sealed class CompileResult
{
    [JsonPropertyName("ok")] public bool Ok { get; set; }
    [JsonPropertyName("errors")] public List<string> Errors { get; set; } = new();
    [JsonPropertyName("warnings")] public List<string> Warnings { get; set; } = new();
    [JsonPropertyName("logs")] public List<QuantLogEntry> Logs { get; set; } = new();
    [JsonPropertyName("changes")] public List<FieldChange> Changes { get; set; } = new();
    [JsonPropertyName("fileName")] public string FileName { get; set; } = "";
    [JsonPropertyName("tdf"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Tdf { get; set; }
    [JsonPropertyName("values"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public CompileValues? Values { get; set; }
    [JsonPropertyName("aa")] public AaResult Aa { get; set; } = new();
    [JsonPropertyName("savedTo"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? SavedTo { get; set; }
}
