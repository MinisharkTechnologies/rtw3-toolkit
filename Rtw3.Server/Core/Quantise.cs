namespace Rtw3.Server.Core;

public enum QuantMode { Nearest, Up, Down }
public sealed record QuantSpec(double Step, double Min, double Max);
public sealed record QuantResult(double Requested, double Realised, double Delta, double Quanta, bool Clamped, bool Exact);

public static class Quantise
{
    private const double Eps = 1e-9;
    public static double JsRound(double value) => Math.Floor(value + 0.5);
    public static double RoundTo(double value, int decimals)
    {
        double factor = Math.Pow(10, decimals);
        return JsRound(value * factor) / factor;
    }
    public static bool HasAtMostDecimals(double value, int decimals)
    {
        double scaled = value * Math.Pow(10, decimals);
        return Math.Abs(scaled - JsRound(scaled)) < 1e-6;
    }
    public static QuantResult Value(double value, QuantSpec spec, QuantMode mode = QuantMode.Nearest)
    {
        double rawQ = value / spec.Step;
        double q = mode switch
        {
            QuantMode.Up => Math.Ceiling(rawQ - Eps),
            QuantMode.Down => Math.Floor(rawQ + Eps),
            _ => Math.Floor(rawQ + 0.5 + Eps)
        };
        double minQ = JsRound(spec.Min / spec.Step);
        double maxQ = JsRound(spec.Max / spec.Step);
        bool outOfRange = value < spec.Min - Eps || value > spec.Max + Eps;
        double clampedQ = Math.Min(maxQ, Math.Max(minQ, q));
        bool clamped = outOfRange || clampedQ != q;
        double realised = RoundTo(clampedQ * spec.Step, 6);
        double delta = RoundTo(realised - value, 6);
        return new QuantResult(value, realised, delta, clampedQ, clamped, Math.Abs(delta) < Eps);
    }
}
