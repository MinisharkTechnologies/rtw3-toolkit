namespace Rtw3.Server.Core;

public sealed record Bounds(double Min, double Max, double Step, int Decimals);
public sealed record ArmourSlotDef(string Key, string Label, double Max);
public sealed record GunCalibreDef(string Key, string TdfKey, string Label, double Min, double Max, int Decimals);
public sealed record GunCountDef(double Min, double Max, string TdfKey, string Label);
public sealed record AaBounds(int MinMm, int MaxMm, int LightMaxMm, int MaxBarrels, int MinBarrelsPerMount, int MaxBarrelsPerMount, int MaxMounts);

public static class Schema
{
    public const double ArmourStepIn = 0.5;
    public const int MaxClassNameLength = 1024;
    public static readonly Bounds SpeedBounds = new(0, 40, 1, 1);
    public static readonly IReadOnlyList<ArmourSlotDef> ArmourSlots = new[]
    {
        new ArmourSlotDef("B", "Belt", 20),
        new ArmourSlotDef("BE", "Belt (extended)", 16),
        new ArmourSlotDef("BU", "Upper belt", 16),
        new ArmourSlotDef("D", "Deck", 16),
        new ArmourSlotDef("DE", "Deck (extended)", 16),
        new ArmourSlotDef("CT", "Conning tower", 21),
        new ArmourSlotDef("T", "Turrets", 26),
        new ArmourSlotDef("TT", "Turret top", 16),
        new ArmourSlotDef("SEC", "Secondary guns", 16)
    };
    public static readonly IReadOnlyList<GunCalibreDef> GunCalibres = new[]
    {
        new GunCalibreDef("main", "Main", "Main calibre", 2, 20, 1),
        new GunCalibreDef("secondary", "Secondary", "Secondary calibre", 2, 16, 1),
        new GunCalibreDef("tertiary", "Tertiary", "Tertiary calibre", 2, 6, 1)
    };
    public static readonly IReadOnlyDictionary<string, GunCountDef> GunCountBounds =
        new Dictionary<string, GunCountDef>
        {
            ["secondary"] = new GunCountDef(0, 24, "SecNo", "Secondary battery guns"),
            ["tertiary"] = new GunCountDef(0, 24, "TerNo", "Tertiary battery guns")
        };
    public static readonly AaBounds Aa = new(12, 40, 26, 1000, 1, 8, 1000);
}
