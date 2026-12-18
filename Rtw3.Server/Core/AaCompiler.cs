using System.Globalization;
namespace Rtw3.Server.Core;

public static class AaCompiler
{
    private static bool IsInteger(double value) => double.IsFinite(value) && value == Math.Truncate(value);
    private static string F(double value) => value.ToString(CultureInfo.InvariantCulture);
    private static string? Band(double mm)
    {
        if (!IsInteger(mm) || mm < Schema.Aa.MinMm || mm > Schema.Aa.MaxMm) return null;
        return mm <= Schema.Aa.LightMaxMm ? "light" : "medium";
    }
    public static string? AaBand(double mm) => Band(mm);
    public static string AaBandLabel(double mm) => Band(mm) switch
    {
        "light" => "Light",
        "medium" => "Medium",
        _ when mm > Schema.Aa.MaxMm => "over 40 mm — Secondary/Tertiary",
        _ when mm < Schema.Aa.MinMm => "below 12 mm — out of contract",
        _ => "integer 12–40 mm only"
    };
    public static AaResult Compile(IEnumerable<AaCalibreInput>? input)
    {
        var errors = new List<string>();
        var entries = new List<AaEntryResult>();
        double light = 0, medium = 0;
        var seen = new Dictionary<double, int>();
        var list = input ?? Enumerable.Empty<AaCalibreInput>();
        int index = 0;
        foreach (var rawRow in list)
        {
            index++;
            int rowNo = index;
            AaCalibreInput row = rawRow ?? new AaCalibreInput();
            double mm = row.Mm ?? 0;
            bool mmValid = IsInteger(mm) && mm >= Schema.Aa.MinMm && mm <= Schema.Aa.MaxMm;
            string? band = mmValid ? Band(mm) : null;
            if (!IsInteger(mm))
                errors.Add($"AA row {rowNo}: calibre must be a whole number of millimetres (got {F(mm)}).");
            else if (mm > Schema.Aa.MaxMm)
                errors.Add($"AA row {rowNo}: {F(mm)} mm is above the AA battery's 12–40 mm contract — anything over 40 mm belongs in the Secondary or Tertiary battery.");
            else if (mm < Schema.Aa.MinMm)
                errors.Add($"AA row {rowNo}: {F(mm)} mm is below the AA battery's 12–40 mm contract (smaller than a .50 cal).");
            if (mmValid)
            {
                if (seen.TryGetValue(mm, out int previous))
                    errors.Add($"AA row {rowNo}: calibre {F(mm)} mm is already declared in row {previous}. One row per calibre — add another mount type to that row instead.");
                else seen[mm] = rowNo;
            }
            var rawGroups = row.Groups ?? new List<AaGroupInput>();
            var groups = new List<AaGroupInput>();
            double rowBarrels = 0, rowMounts = 0;
            if (rawGroups.Count == 0)
                errors.Add($"AA row {rowNo}: declare at least one mount type (mounts × barrels per mount).");
            for (int gi = 0; gi < rawGroups.Count; gi++)
            {
                var group = rawGroups[gi] ?? new AaGroupInput();
                double mounts = group.Mounts ?? 0;
                double barrels = group.Barrels ?? 0;
                bool groupOk = true;
                if (!IsInteger(mounts) || mounts < 0 || mounts > Schema.Aa.MaxMounts)
                {
                    errors.Add($"AA row {rowNo}, mount type {gi + 1}: mounts must be a whole number between 0 and {Schema.Aa.MaxMounts} (got {F(mounts)}).");
                    groupOk = false;
                }
                if (!IsInteger(barrels) || barrels < Schema.Aa.MinBarrelsPerMount || barrels > Schema.Aa.MaxBarrelsPerMount)
                {
                    errors.Add($"AA row {rowNo}, mount type {gi + 1}: barrels per mount must be a whole number between {Schema.Aa.MinBarrelsPerMount} and {Schema.Aa.MaxBarrelsPerMount} (got {F(barrels)}).");
                    groupOk = false;
                }
                if (!groupOk) continue;
                groups.Add(new AaGroupInput { Mounts = mounts, Barrels = barrels });
                rowMounts += mounts;
                rowBarrels += mounts * barrels;
            }
            if (band == "light") light += rowBarrels;
            else if (band == "medium") medium += rowBarrels;
            entries.Add(new AaEntryResult { Mm = mm, Band = band, Barrels = rowBarrels, Mounts = rowMounts, Groups = groups });
        }
        if (light > Schema.Aa.MaxBarrels) errors.Add($"Light AA total is {F(light)} barrels, above the game's LAA spinner limit of {Schema.Aa.MaxBarrels}.");
        if (medium > Schema.Aa.MaxBarrels) errors.Add($"Medium AA total is {F(medium)} barrels, above the game's MAA spinner limit of {Schema.Aa.MaxBarrels}.");
        return new AaResult { Ok = errors.Count == 0, Errors = errors, Entries = entries, LightBarrels = light, MediumBarrels = medium, LAA = light, MAA = medium };
    }
}
