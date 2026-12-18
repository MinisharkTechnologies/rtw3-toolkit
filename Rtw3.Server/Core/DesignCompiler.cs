using System.Globalization;
using System.Text.RegularExpressions;
namespace Rtw3.Server.Core;

public static class DesignCompiler
{
    public static string SanitizeFileBase(string name)
    {
        string cleaned = Regex.Replace(name, "[^A-Za-z0-9 _.-]+", "_");
        cleaned = Regex.Replace(cleaned, "^[ .]+|[ .]+$", "");
        if (cleaned.Length > 48) cleaned = cleaned[..48];
        return cleaned.Length == 0 ? "design" : cleaned;
    }
    public static CompileResult Compile(CompileInput input)
    {
        var baseSections = Tdf.ParseDesign(input.BaseText);
        baseSections.TryGetValue("Guns", out var baseGuns);
        baseSections.TryGetValue("Data", out var baseData);
        double baseSecCount = baseGuns is not null && baseGuns.TryGetValue("SecNo", out string? secText) ? Tdf.ParseNumber(secText) : 0;
        double baseTerCount = baseGuns is not null && baseGuns.TryGetValue("TerNo", out string? terText) ? Tdf.ParseNumber(terText) : 0;
        if (baseSecCount == 0 || double.IsNaN(baseSecCount)) baseSecCount = 0;
        if (baseTerCount == 0 || double.IsNaN(baseTerCount)) baseTerCount = 0;
        var resolved = ShipResolver.Resolve(input, new CountDefaults(baseSecCount, baseTerCount));
        var warnings = new List<string>(resolved.Warnings);
        var errors = new List<string>(resolved.Errors);
        string rawClassName = input.ClassName?.Trim() ?? "";
        string baseStem = input.BaseFile.EndsWith(".tdf", StringComparison.OrdinalIgnoreCase) ? input.BaseFile[..^4] : input.BaseFile;
        string desiredName = rawClassName.Length > 0 ? rawClassName : baseStem + "-mod";
        string fileName = SanitizeFileBase(desiredName) + ".tdf";
        if (rawClassName.Length > 0 && SanitizeFileBase(rawClassName) != rawClassName)
            warnings.Add($@"Class name ""{rawClassName}"" was adjusted to ""{SanitizeFileBase(rawClassName)}"" for the output file name (Name field keeps the original).");
        double baseLaa = baseData is not null && baseData.TryGetValue("LAA", out string? laaText) ? Tdf.ParseNumber(laaText) : 0;
        double baseMaa = baseData is not null && baseData.TryGetValue("MAA", out string? maaText) ? Tdf.ParseNumber(maaText) : 0;
        if ((input.Aa is null || input.Aa.Count == 0) && input.AaOverride is null && (baseLaa > 0 || baseMaa > 0))
            warnings.Add($"Base design carries LAA={baseLaa.ToString(CultureInfo.InvariantCulture)}, MAA={baseMaa.ToString(CultureInfo.InvariantCulture)}; with no AA rows this template will set both to 0.");
        if (!resolved.Ok || resolved.Values is null)
            return new CompileResult { Ok = false, Errors = errors, Warnings = warnings, Logs = resolved.Logs, Changes = new List<FieldChange>(), FileName = fileName, Aa = resolved.Aa };
        var values = resolved.Values;
        var doc = new Tdf.TdfDocument(input.BaseText);
        var changes = new List<FieldChange>();
        void Apply(string section, string key, object value)
        {
            string to = Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
            string? from = doc.Get(section, key);
            if (from == to) return;
            doc.Set(section, key, to);
            changes.Add(new FieldChange { Section = section, Key = key, From = from, To = to });
        }
        if (rawClassName.Length > 0) Apply("Data", "Name", rawClassName);
        Apply("Data", "Speed", values.Speed);
        Apply("Data", "DesignSpeed", values.Speed);
        foreach (var slot in Schema.ArmourSlots) Apply("Armor", slot.Key, Quantise.JsRound(values.Armour[slot.Key] / Schema.ArmourStepIn));
        Apply("Guns", "Main", values.Guns.Main);
        Apply("Guns", "Secondary", values.Guns.Secondary);
        Apply("Guns", "Tertiary", values.Guns.Tertiary);
        Apply("Guns", "SecNo", values.Guns.SecondaryCount);
        Apply("Guns", "TerNo", values.Guns.TertiaryCount);
        Apply("Data", "LAA", values.Aa.LAA);
        Apply("Data", "MAA", values.Aa.MAA);
        return new CompileResult { Ok = true, Errors = new List<string>(), Warnings = warnings, Logs = resolved.Logs, Changes = changes, FileName = fileName, Tdf = doc.ToString(), Values = values, Aa = resolved.Aa };
    }
}

