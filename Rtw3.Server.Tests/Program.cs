using Rtw3.Server.Core;
int passed = 0;
void Check(string name, Action action)
{
    try { action(); passed++; Console.WriteLine("PASS " + name); }
    catch (Exception ex) { Environment.ExitCode = 1; Console.WriteLine("FAIL " + name + ": " + ex.Message); }
}
void True(bool condition, string message) { if (!condition) throw new Exception(message); }
void Equal<T>(T expected, T actual) { if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"expected {expected}, got {actual}"); }
void Near(double expected, double actual) { if (Math.Abs(expected - actual) > 1e-6) throw new Exception($"expected {expected}, got {actual}"); }
Check("quantiser: speed 27.5 -> 28", () =>
 {
    var q = Quantise.Value(27.5, new QuantSpec(1, 0, 40));
    Equal(28.0, q.Realised); Near(0.5, q.Delta); True(!q.Clamped, "unexpected clamp");
 });
Check("quantiser: armour 1.37 -> 1.5", () =>
 {
    var q = Quantise.Value(1.37, new QuantSpec(0.5, 0, 20));
    Equal(1.5, q.Realised); Near(0.13, q.Delta);
 });
Check("quantiser: calibre 4.7 -> 5", () => Equal(5.0, Quantise.Value(4.7, new QuantSpec(1, 2, 20)).Realised));
Check("quantiser: up / down / clamp", () =>
 {
    Equal(28.0, Quantise.Value(27.1, new QuantSpec(1, 0, 40), QuantMode.Up).Realised);
    Equal(27.0, Quantise.Value(27.9, new QuantSpec(1, 0, 40), QuantMode.Down).Realised);
    var q = Quantise.Value(41, new QuantSpec(1, 0, 40));
    Equal(40.0, q.Realised); True(q.Clamped, "expected clamp");
 });
Check("quantiser: half-down tie policy", () =>
 {
    var spec = new QuantSpec(1, 2, 20);
    Equal(13.0, Quantise.Value(13.5, spec, QuantMode.Nearest, QuantTie.HalfDown).Realised);
    Equal(4.0, Quantise.Value(4.5, spec, QuantMode.Nearest, QuantTie.HalfDown).Realised);
    Equal(2.0, Quantise.Value(2.5, spec, QuantMode.Nearest, QuantTie.HalfDown).Realised);
    Equal(13.0, Quantise.Value(13.49, spec, QuantMode.Nearest, QuantTie.HalfDown).Realised);
    Equal(14.0, Quantise.Value(13.51, spec, QuantMode.Nearest, QuantTie.HalfDown).Realised);
 });
Check("resolver: Nearest calibre .5 ties round down", () =>
 {
    var resolved = ShipResolver.Resolve(new ResolveInput
    {
        Mode = "nearest", Speed = 18,
        Armour = Schema.ArmourSlots.ToDictionary(slot => slot.Key, _ => (double?)0),
        Guns = new GunsInput { Main = 13.5, Secondary = 4.5, Tertiary = 3.5, SecondaryCount = 0, TertiaryCount = 0 },
        Aa = new()
    });
    True(resolved.Ok, string.Join(" | ", resolved.Errors));
    Equal(13.0, resolved.Values!.Guns.Main);
    Equal(4.0, resolved.Values.Guns.Secondary);
    Equal(3.0, resolved.Values.Guns.Tertiary);
 });
Check("AA: light and medium batteries", () =>
 {
    var result = AaCompiler.Compile(new[]
    {
        new AaCalibreInput { Mm = 25, Groups = new() { new AaGroupInput { Mounts = 52, Barrels = 3 }, new AaGroupInput { Mounts = 6, Barrels = 1 } } },
        new AaCalibreInput { Mm = 13, Groups = new() { new AaGroupInput { Mounts = 2, Barrels = 2 } } },
        new AaCalibreInput { Mm = 40, Groups = new() { new AaGroupInput { Mounts = 12, Barrels = 2 } } },
        new AaCalibreInput { Mm = 28, Groups = new() { new AaGroupInput { Mounts = 4, Barrels = 1 } } }
    });
    True(result.Ok, string.Join(" | ", result.Errors)); Equal(166.0, result.LAA); Equal(28.0, result.MAA);
 });
Check("AA: band split", () =>
 {
    Equal("light", AaCompiler.AaBand(12)); Equal("light", AaCompiler.AaBand(26));
    Equal("medium", AaCompiler.AaBand(27)); Equal("medium", AaCompiler.AaBand(40));
    Equal<string?>(null, AaCompiler.AaBand(11)); Equal<string?>(null, AaCompiler.AaBand(41)); Equal<string?>(null, AaCompiler.AaBand(25.5));
 });
Check("AA: duplicate calibre refused", () =>
 {
    var result = AaCompiler.Compile(new[] { new AaCalibreInput { Mm = 25, Groups = new() { new AaGroupInput { Mounts = 1, Barrels = 1 } } }, new AaCalibreInput { Mm = 25, Groups = new() { new AaGroupInput { Mounts = 2, Barrels = 1 } } } });
    True(!result.Ok && result.Errors.Any(error => error.Contains("already declared")), "duplicate was accepted");
 });
Check("AA: 127 mm outside contract", () =>
 {
    var result = AaCompiler.Compile(new[] { new AaCalibreInput { Mm = 127, Groups = new() { new AaGroupInput { Mounts = 12, Barrels = 2 } } } });
    True(!result.Ok && result.Errors.Any(error => error.Contains("Secondary or Tertiary")), "wrong error");
 });
Check("AA: spinner limit enforced", () =>
 {
    var result = AaCompiler.Compile(new[] { new AaCalibreInput { Mm = 20, Groups = new() { new AaGroupInput { Mounts = 251, Barrels = 4 } } } });
    True(!result.Ok && result.Errors.Any(error => error.Contains("1000")), "limit was not enforced");
 });
string? FindGameFixture()
{
    string? explicitDir = Environment.GetEnvironmentVariable("RTW3_GAME_DIR");
    var candidates = new List<string>();
    if (!string.IsNullOrWhiteSpace(explicitDir)) candidates.Add(Path.Combine(explicitDir, "Data", "IDes", "B3A0.tdf"));
    foreach (string start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
    {
        var directory = new DirectoryInfo(start);
        while (directory is not null)
        {
            candidates.Add(Path.Combine(directory.FullName, "Data", "IDes", "B3A0.tdf"));
            candidates.Add(Path.Combine(directory.FullName, "Rule The Waves III", "Data", "IDes", "B3A0.tdf"));
            directory = directory.Parent;
        }
    }
    foreach (string candidate in candidates) if (File.Exists(candidate)) return Path.GetFullPath(candidate);
    return null;
}
string? gameFile = FindGameFixture();
string crlf = ((char)13).ToString() + ((char)10).ToString();
if (gameFile is not null)
{
    Check("TDF: patch B3A0 and round-trip", () =>
    {
        string raw = File.ReadAllText(gameFile, System.Text.Encoding.Latin1);
        var result = DesignCompiler.Compile(new CompileInput
        {
            BaseFile = "B3A0.tdf", BaseText = raw, Mode = "nearest", ClassName = "Test Ship", Speed = 27.5,
            Armour = new() { ["B"] = 13.37, ["BE"] = 4, ["BU"] = 3, ["D"] = 2.5, ["DE"] = 1, ["CT"] = 12.5, ["T"] = 12.5, ["TT"] = 3, ["SEC"] = 6 },
            Guns = new GunsInput { Main = 14.7, Secondary = 4.7, Tertiary = 3, SecondaryCount = 14, TertiaryCount = 8 },
            Aa = new() { new AaCalibreInput { Mm = 25, Groups = new() { new AaGroupInput { Mounts = 52, Barrels = 3 }, new AaGroupInput { Mounts = 6, Barrels = 1 } } }, new AaCalibreInput { Mm = 40, Groups = new() { new AaGroupInput { Mounts = 10, Barrels = 2 } } } }
        });
        True(result.Ok, string.Join(" | ", result.Errors));
        var design = Tdf.ParseDesign(result.Tdf!);
        Equal("Test Ship", design["Data"]["Name"]); Equal("28", design["Data"]["Speed"]); Equal("28", design["Data"]["DesignSpeed"]);
        Equal("162", design["Data"]["LAA"]); Equal("20", design["Data"]["MAA"]); Equal("27", design["Armor"]["B"]);
        Equal("15", design["Guns"]["Main"]); Equal("5", design["Guns"]["Secondary"]); Equal("14", design["Guns"]["SecNo"]); Equal("8", design["Guns"]["TerNo"]);
        Equal("Test Ship.tdf", result.FileName); True(result.Changes.Any(change => change.Key == "B" && change.From == "25" && change.To == "27"), "missing armour change");
        Equal("29000", design["Data"]["Displacement"]); Equal("3", design["Turret0"]["Guns"]); True(result.Tdf!.Contains(crlf), "CRLF not preserved");
    });
    Check("TDF: decimal precision and range validation", () =>
    {
        string raw = File.ReadAllText(gameFile, System.Text.Encoding.Latin1);
        var result = DesignCompiler.Compile(new CompileInput
        {
            BaseFile = "B3A0.tdf", BaseText = raw, Speed = 27.55,
            Armour = new() { ["B"] = 13.375, ["BE"] = 4, ["BU"] = 3, ["D"] = 2.5, ["DE"] = 1, ["CT"] = 12.5, ["T"] = 12.5, ["TT"] = 3, ["SEC"] = 6 },
            Guns = new GunsInput { Main = 14.7, Secondary = 4.7, Tertiary = 3, SecondaryCount = 14, TertiaryCount = 8 }, Aa = new()
        });
        True(!result.Ok && result.Errors.Any(error => error.Contains("at most 1 decimal")), "speed precision was not rejected");
        True(result.Errors.Any(error => error.Contains("at most 2 decimal")), "armour precision was not rejected");
    });
}
Check("TDF document: preserves BOM and CRLF", () =>
 {
    string raw = Tdf.BomFeff + "[Data]" + crlf + "Speed=18" + crlf;
    var document = new Tdf.TdfDocument(raw);
    document.Set("Data", "Speed", "21");
    Equal(Tdf.BomFeff + "[Data]" + crlf + "Speed=21" + crlf, document.ToString());
 });
if (Environment.ExitCode == 0) Console.WriteLine($"all {passed} checks passed");
else Console.WriteLine($"{passed} checks passed; failures remain");
