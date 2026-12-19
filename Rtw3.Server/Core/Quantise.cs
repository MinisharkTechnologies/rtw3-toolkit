namespace Rtw3.Server.Core;

public enum QuantMode { Nearest, Up, Down }
public enum QuantTie { HalfUp, HalfDown, HalfEven }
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
    public static QuantResult Value(double value, QuantSpec spec, QuantMode mode = QuantMode.Nearest, QuantTie tie = QuantTie.HalfUp)
    {
        double rawQ = value / spec.Step;
        double q;
        if (mode == QuantMode.Up) q = Math.Ceiling(rawQ - Eps);
        else if (mode == QuantMode.Down) q = Math.Floor(rawQ + Eps);
        else
        {
            double lower = Math.Floor(rawQ);
            double fraction = rawQ - lower;
            if (fraction > 0.5 + Eps) q = lower + 1;
            else if (fraction < 0.5 - Eps) q = lower;
            else q = tie switch
            {
                QuantTie.HalfDown => lower,
                QuantTie.HalfEven => Math.Abs(lower % 2) < 0.5 ? lower : lower + 1,
                _ => lower + 1
            };
        }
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
