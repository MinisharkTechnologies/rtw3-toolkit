using System.Globalization;
namespace Rtw3.Server.Core;

public static class Tdf
{
    public const string BomFeff = "﻿";
    public const string BomLatin1 = "ï»¿";
    public const double ArmourStepIn = 0.5;
    public static string StripBom(string raw)
    {
        if (raw.StartsWith(BomFeff, StringComparison.Ordinal)) return raw[1..];
        if (raw.StartsWith(BomLatin1, StringComparison.Ordinal)) return raw[3..];
        return raw;
    }
    private static string[] Lines(string text) => text.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None);
    private static bool Header(string line, out string name)
    {
        string trimmed = line.Trim();
        if (trimmed.Length >= 3 && trimmed[0] == '[' && trimmed[^1] == ']')
        {
            name = trimmed[1..^1];
            return true;
        }
        name = "";
        return false;
    }
    public static Dictionary<string, Dictionary<string, string>> ParseDesign(string raw)
    {
        var output = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
        Dictionary<string, string>? current = null;
        foreach (string line in Lines(StripBom(raw)))
        {
            string trimmed = line.Trim();
            if (trimmed.Length == 0) continue;
            if (Header(trimmed, out string section))
            {
                current = new Dictionary<string, string>(StringComparer.Ordinal);
                output[section] = current;
                continue;
            }
            if (current is null) continue;
            int equals = trimmed.IndexOf('=');
            if (equals < 0) continue;
            current[trimmed[..equals].Trim()] = trimmed[(equals + 1)..].Trim();
        }
        return output;
    }
    public static double ParseNumber(string? value, double defaultValue = 0)
    {
        if (value is not null && double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed) && double.IsFinite(parsed)) return parsed;
        return defaultValue;
    }
    private static int Int(string? value, int defaultValue = 0) => (int)Math.Truncate(ParseNumber(value, defaultValue));
    private static double Number(string? value, double defaultValue = 0) => ParseNumber(value, defaultValue);
    public sealed record ArmourSlot(string Key, string Label, double Inches);
    public sealed record GunInfo(double Main, double Secondary, double Tertiary, double MainQuality, double SecQuality, double TerQuality, double SecondaryCount, double TertiaryCount);
    public sealed record AaInfo(double Light, double Medium, double LightDir, double MediumDir);
    public sealed record WeightInfo(double Hull, double Armour, double Engines, double Total);
    public sealed record TurretInfo(int Idx, double Guns, string Pos, double Nominal);
    public sealed class ShipDesign
    {
        public ShipDesign(string source, string raw) { Source = source; Sections = ParseDesign(raw); }
        public string Source { get; }
        public Dictionary<string, Dictionary<string, string>> Sections { get; }
        public string? Get(string section, string key) => Sections.TryGetValue(section, out var values) && values.TryGetValue(key, out string? result) ? result : null;
        public int I(string section, string key, int defaultValue = 0) => Int(Get(section, key), defaultValue);
        public double F(string section, string key, double defaultValue = 0) => Number(Get(section, key), defaultValue);
        public string Name => Get("Data", "Name") ?? "";
        public string Type => Get("Data", "ShipType") ?? "?";
        public int Year => I("Data", "BuildYear");
        public int Tons => I("Data", "Displacement");
        public int Speed => I("Data", "Speed");
        public int Hp => I("Data", "Hp");
        public int Cost => I("Data", "Cost");
        public int Upkeep => I("Data", "Maintenance");
        public IReadOnlyList<ArmourSlot> Armour()
        {
            var labels = new Dictionary<string, string>
            {
                ["B"] = "Belt",
                ["BE"] = "Belt (extended)",
                ["BU"] = "Upper belt",
                ["D"] = "Deck",
                ["DE"] = "Deck (ext.)",
                ["CT"] = "Conning tower",
                ["T"] = "Turrets",
                ["TT"] = "Turret top",
                ["SEC"] = "Secondary"
            };
            return labels.Select(pair => new ArmourSlot(pair.Key, pair.Value, I("Armor", pair.Key) / 2.0)).ToArray();
        }
        public GunInfo Guns() => new(I("Guns", "Main"), I("Guns", "Secondary"), I("Guns", "Tertiary"), I("Guns", "MQ"), I("Guns", "SQ"), I("Guns", "TQ"), I("Guns", "SecNo"), I("Guns", "TerNo"));
        public AaInfo Aa() => new(I("Data", "LAA"), I("Data", "MAA"), I("Data", "AADir"), I("Data", "MAADir"));
        public WeightInfo Weights() => new(I("Weights", "HullWeight"), I("Weights", "ArmorWeight"), I("Weights", "EngineWeight"), I("Data", "WeightResult"));
        public IReadOnlyList<TurretInfo> Turrets()
        {
            var output = new List<TurretInfo>();
            for (int i = 0; i < 20; i++)
            {
                string section = $"Turret{i}";
                if (!Sections.ContainsKey(section)) continue;
                output.Add(new TurretInfo(i, I(section, "Guns"), Get(section, "Pos") ?? "?", I(section, "Nominal")));
            }
            return output;
        }
    }
    public sealed class TdfDocument
    {
        private readonly List<string> lines;
        private readonly string eol;
        private readonly string bom;
        public TdfDocument(string raw)
        {
            bom = raw.StartsWith(BomFeff, StringComparison.Ordinal) ? BomFeff : raw.StartsWith(BomLatin1, StringComparison.Ordinal) ? BomLatin1 : "";
            string body = raw[bom.Length..];
            eol = body.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
            lines = Lines(body).ToList();
        }
        private (int Start, int End)? Locate(string section)
        {
            int start = -1;
            for (int i = 0; i < lines.Count; i++)
            {
                string trimmed = lines[i].TrimEnd();
                if (trimmed.Length < 3 || trimmed[0] != '[' || trimmed[^1] != ']') continue;
                if (start >= 0) return (start, i);
                if (trimmed[1..^1] == section) start = i;
            }
            return start >= 0 ? (start, lines.Count) : null;
        }
        public string? Get(string section, string key)
        {
            var location = Locate(section);
            if (location is null) return null;
            string prefix = key + "=";
            for (int i = location.Value.Start + 1; i < location.Value.End; i++)
                if (lines[i].StartsWith(prefix, StringComparison.Ordinal)) return lines[i][prefix.Length..];
            return null;
        }
        public void Set(string section, string key, object value)
        {
            var location = Locate(section);
            if (location is null) throw new InvalidOperationException($"Section [{section}] not found in design file");
            string prefix = key + "=";
            string text = Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
            for (int i = location.Value.Start + 1; i < location.Value.End; i++)
            {
                if (lines[i].StartsWith(prefix, StringComparison.Ordinal))
                {
                    lines[i] = prefix + text;
                    return;
                }
            }
            int insertAt = location.Value.End;
            while (insertAt > location.Value.Start + 1 && lines[insertAt - 1] == "") insertAt--;
            lines.Insert(insertAt, prefix + text);
        }
        public override string ToString() => bom + string.Join(eol, lines);
    }
}
