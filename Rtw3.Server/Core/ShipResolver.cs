using System.Globalization;
using System.Text.Json;
namespace Rtw3.Server.Core;

public static class ShipResolver
{
    private sealed record SlotQuant(QuantResult Q, double Stored);
    private static readonly JsonSerializerOptions ExportOptions = new() { WriteIndented = true };
    private static QuantMode ParseMode(string? mode) => mode switch
    {
        "up" => QuantMode.Up,
        "down" => QuantMode.Down,
        _ => QuantMode.Nearest
    };
    private static QuantLogEntry Log(string key, string label, double requested, double realised, string unit, double delta, bool clamped) =>
        new() { Key = key, Label = label, Requested = requested, Realised = realised, Unit = unit, Delta = delta, Clamped = clamped };
    public static ResolveResult Resolve(ResolveInput input, CountDefaults? defaults = null)
    {
        QuantMode mode = ParseMode(input.Mode);
        var errors = new List<string>();
        var warnings = new List<string>();
        var logs = new List<QuantLogEntry>();
        string className = input.ClassName?.Trim() ?? "";
        if (className.Length > Schema.MaxClassNameLength)
            errors.Add($"Class name: at most {Schema.MaxClassNameLength} characters (got {className.Length}).");
        if (className.Any(char.IsControl))
            errors.Add("Class name: control characters (line breaks, tabs and the like) are not allowed.");
        QuantResult? speedOut = null;
        if (!input.Speed.HasValue)
        {
            errors.Add("Speed: enter a number of knots (decimals allowed, 1 decimal place max).");
        }
        else
        {
            double speedIn = input.Speed.Value;
            if (!Quantise.HasAtMostDecimals(speedIn, Schema.SpeedBounds.Decimals))
                errors.Add($"Speed: accepts at most {Schema.SpeedBounds.Decimals} decimal place (got {speedIn.ToString(CultureInfo.InvariantCulture)}).");
            else
            {
                speedOut = Quantise.Value(speedIn, new QuantSpec(Schema.SpeedBounds.Step, Schema.SpeedBounds.Min, Schema.SpeedBounds.Max), mode);
                logs.Add(Log("Speed", "Speed", speedIn, speedOut.Realised, "kn", speedOut.Delta, speedOut.Clamped));
                if (speedOut.Clamped) warnings.Add($"Speed {speedIn.ToString(CultureInfo.InvariantCulture)} kn is outside the game's 0–40 kn range; clamped to {speedOut.Realised.ToString(CultureInfo.InvariantCulture)} kn.");
            }
        }
        var armourIn = input.Armour ?? new Dictionary<string, double?>();
        var armourOut = new Dictionary<string, SlotQuant>();
        foreach (var slot in Schema.ArmourSlots)
        {
            double? raw = armourIn.TryGetValue(slot.Key, out double? value) ? value : null;
            if (!raw.HasValue)
            {
                errors.Add($"{slot.Label}: enter an armour thickness in inches.");
                continue;
            }
            if (!Quantise.HasAtMostDecimals(raw.Value, 2))
            {
                errors.Add($"{slot.Label}: armour accepts at most 2 decimal places (got {raw.Value.ToString(CultureInfo.InvariantCulture)}).");
                continue;
            }
            var q = Quantise.Value(raw.Value, new QuantSpec(Schema.ArmourStepIn, 0, slot.Max), mode);
            logs.Add(Log(slot.Key, slot.Label, raw.Value, q.Realised, "in", q.Delta, q.Clamped));
            if (q.Clamped) warnings.Add($"{slot.Label}: {raw.Value.ToString(CultureInfo.InvariantCulture)} in is outside the game's 0–{slot.Max.ToString(CultureInfo.InvariantCulture)} in range; clamped to {q.Realised.ToString(CultureInfo.InvariantCulture)} in.");
            armourOut[slot.Key] = new SlotQuant(q, Quantise.JsRound(q.Realised / Schema.ArmourStepIn));
        }
        var gunsIn = input.Guns ?? new GunsInput();
        var calibreOut = new Dictionary<string, SlotQuant>();
        foreach (var def in Schema.GunCalibres)
        {
            double? raw = def.Key switch
            {
                "main" => gunsIn.Main,
                "secondary" => gunsIn.Secondary,
                _ => gunsIn.Tertiary
            };
            if (!raw.HasValue)
            {
                errors.Add($"{def.Label}: enter a calibre in inches.");
                continue;
            }
            if (!Quantise.HasAtMostDecimals(raw.Value, def.Decimals))
            {
                errors.Add($"{def.Label}: accepts at most {def.Decimals} decimal place (got {raw.Value.ToString(CultureInfo.InvariantCulture)}).");
                continue;
            }
            // Calibre ties round down under Nearest: conservative naval design policy.
            var q = Quantise.Value(raw.Value, new QuantSpec(1, def.Min, def.Max), mode, QuantTie.HalfDown);
            logs.Add(Log(def.Key, def.Label, raw.Value, q.Realised, "in", q.Delta, q.Clamped));
            if (q.Clamped) warnings.Add($"{def.Label}: {raw.Value.ToString(CultureInfo.InvariantCulture)} in is outside the game's {def.Min.ToString(CultureInfo.InvariantCulture)}–{def.Max.ToString(CultureInfo.InvariantCulture)} in range; clamped to {q.Realised.ToString(CultureInfo.InvariantCulture)} in.");
            calibreOut[def.Key] = new SlotQuant(q, Quantise.JsRound(q.Realised));
        }
        var countOut = new Dictionary<string, double>();
        foreach (string key in new[] { "secondary", "tertiary" })
        {
            var def = Schema.GunCountBounds[key];
            double? rawField = key == "secondary" ? gunsIn.SecondaryCount : gunsIn.TertiaryCount;
            if (!rawField.HasValue)
            {
                double? defaultValue = key == "secondary" ? defaults?.SecondaryCount : defaults?.TertiaryCount;
                if (!defaultValue.HasValue) errors.Add($"{def.Label}: enter a whole number of guns.");
                else countOut[key] = defaultValue.Value;
                continue;
            }
            double raw = rawField.Value;
            if (!double.IsFinite(raw) || raw != Math.Truncate(raw))
            {
                errors.Add($"{def.Label}: must be a whole number of guns (got {raw.ToString(CultureInfo.InvariantCulture)}).");
                continue;
            }
            bool clamped = raw < def.Min || raw > def.Max;
            double clampedValue = Math.Min(def.Max, Math.Max(def.Min, raw));
            if (clamped) warnings.Add($"{def.Label}: {raw.ToString(CultureInfo.InvariantCulture)} is outside the game's {def.Min.ToString(CultureInfo.InvariantCulture)}–{def.Max.ToString(CultureInfo.InvariantCulture)} range; clamped to {clampedValue.ToString(CultureInfo.InvariantCulture)}.");
            logs.Add(Log(key + "Count", def.Label, raw, clampedValue, "guns", clampedValue - raw, clamped));
            countOut[key] = clampedValue;
        }
        AaResult aa;
        if (input.AaOverride is { } overrideValue)
        {
            double light = Math.Clamp(Quantise.JsRound(overrideValue.Light ?? 0), 0, 1000);
            double medium = Math.Clamp(Quantise.JsRound(overrideValue.Medium ?? 0), 0, 1000);
            aa = new AaResult { Ok = true, LightBarrels = light, MediumBarrels = medium, LAA = light, MAA = medium };
        }
        else
        {
            aa = AaCompiler.Compile(input.Aa);
            errors.AddRange(aa.Errors);
        }
        if (aa.Ok)
        {
            logs.Add(Log("LAA", input.AaOverride is null ? "Light AA (12–26 mm)" : "Light AA (kept)", aa.LightBarrels, aa.LAA, "barrels", 0, false));
            logs.Add(Log("MAA", input.AaOverride is null ? "Medium AA (27–40 mm)" : "Medium AA (kept)", aa.MediumBarrels, aa.MAA, "barrels", 0, false));
        }
        if (errors.Count > 0) return new ResolveResult { Ok = false, Errors = errors, Warnings = warnings, Logs = logs, Aa = aa, Values = null };
        var armourValues = new Dictionary<string, double>();
        foreach (var slot in Schema.ArmourSlots) armourValues[slot.Key] = armourOut[slot.Key].Q.Realised;
        var values = new CompileValues
        {
            Speed = speedOut?.Realised ?? 0,
            Armour = armourValues,
            Guns = new CompiledGuns
            {
                Main = calibreOut["main"].Stored,
                Secondary = calibreOut["secondary"].Stored,
                Tertiary = calibreOut["tertiary"].Stored,
                SecondaryCount = countOut["secondary"],
                TertiaryCount = countOut["tertiary"]
            },
            Aa = new CompiledAa { LAA = aa.LAA, MAA = aa.MAA }
        };
        return new ResolveResult { Ok = true, Errors = errors, Warnings = warnings, Logs = logs, Aa = aa, Values = values };
    }
    private static readonly Dictionary<string, string> ArmourExportKeys = new()
    {
        ["B"] = "belt",
        ["BE"] = "belt_extended",
        ["BU"] = "upper_belt",
        ["D"] = "deck",
        ["DE"] = "deck_extended",
        ["CT"] = "conning_tower",
        ["T"] = "turrets",
        ["TT"] = "turret_top",
        ["SEC"] = "secondary_guns"
    };
    public static string BuildExportJson(CompileValues values, string? className = null)
    {
        var armourNames = new Dictionary<string, double>();
        var armourTdf = new Dictionary<string, double>();
        foreach (var slot in Schema.ArmourSlots)
        {
            armourNames[ArmourExportKeys[slot.Key]] = values.Armour[slot.Key];
            armourTdf[slot.Key] = Quantise.JsRound(values.Armour[slot.Key] / Schema.ArmourStepIn);
        }
        var data = new Dictionary<string, object?>
        {
            ["Speed"] = values.Speed,
            ["DesignSpeed"] = values.Speed,
            ["LAA"] = values.Aa.LAA,
            ["MAA"] = values.Aa.MAA
        };
        string name = (className ?? "").Trim();
        if (name.Length > 0) data["Name"] = name;
        var output = new Dictionary<string, object?>
        {
            ["designer"] = new Dictionary<string, object?>
            {
                ["class_name"] = name.Length > 0 ? name : (string?)null,
                ["speed_kn"] = values.Speed,
                ["armour_in"] = armourNames,
                ["guns"] = new Dictionary<string, object?>
                {
                    ["main_calibre_in"] = values.Guns.Main,
                    ["secondary_calibre_in"] = values.Guns.Secondary,
                    ["tertiary_calibre_in"] = values.Guns.Tertiary,
                    ["secondary_count"] = values.Guns.SecondaryCount,
                    ["tertiary_count"] = values.Guns.TertiaryCount
                },
                ["aa"] = new Dictionary<string, object?>
                {
                    ["light_barrels_LAA"] = values.Aa.LAA,
                    ["medium_barrels_MAA"] = values.Aa.MAA
                }
            },
            ["tdf_storage"] = new Dictionary<string, object?>
            {
                ["Data"] = data,
                ["Armor"] = armourTdf,
                ["Guns"] = new Dictionary<string, object?>
                {
                    ["Main"] = values.Guns.Main,
                    ["Secondary"] = values.Guns.Secondary,
                    ["Tertiary"] = values.Guns.Tertiary,
                    ["SecNo"] = values.Guns.SecondaryCount,
                    ["TerNo"] = values.Guns.TertiaryCount
                }
            }
        };
        return JsonSerializer.Serialize(output, ExportOptions);
    }
}
