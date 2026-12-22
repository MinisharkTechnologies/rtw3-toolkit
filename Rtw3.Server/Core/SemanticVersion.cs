using System.Globalization;

namespace Rtw3.Server.Core;

/// <summary>
/// Version parsing and SemVer 2.0.0 precedence, used by the update checker to decide whether a
/// release tag is newer than the running build. Accepts an optional leading "v" and 1-4 numeric parts.
/// </summary>
public sealed class SemanticVersion : IComparable<SemanticVersion>
{
    private readonly int[] numbers;
    private readonly string[] prerelease;

    private SemanticVersion(int[] numbers, string[] prerelease)
    {
        this.numbers = numbers;
        this.prerelease = prerelease;
    }

    public int Major => numbers[0];
    public int Minor => numbers.Length > 1 ? numbers[1] : 0;
    public int Patch => numbers.Length > 2 ? numbers[2] : 0;

    public static bool TryParse(string? text, out SemanticVersion? version)
    {
        version = null;
        if (string.IsNullOrWhiteSpace(text)) return false;
        string value = text.Trim();
        if (value.Length > 1 && (value[0] == 'v' || value[0] == 'V')) value = value[1..];
        int plus = value.IndexOf('+');
        if (plus >= 0) value = value[..plus];

        string[] prerelease = Array.Empty<string>();
        int dash = value.IndexOf('-');
        if (dash >= 0)
        {
            string pre = value[(dash + 1)..];
            value = value[..dash];
            if (pre.Length == 0) return false;
            prerelease = pre.Split('.');
            foreach (string id in prerelease)
            {
                if (id.Length == 0) return false;
                if (!id.All(c => char.IsAsciiLetterOrDigit(c) || c == '-')) return false;
                if (id.Length > 1 && id[0] == '0' && id.All(char.IsAsciiDigit)) return false;
            }
        }

        string[] parts = value.Split('.');
        if (parts.Length < 1 || parts.Length > 4) return false;
        int[] numbers = new int[parts.Length];
        for (int i = 0; i < parts.Length; i++)
        {
            if (parts[i].Length == 0 || !parts[i].All(char.IsAsciiDigit)) return false;
            if (parts[i].Length > 1 && parts[i][0] == '0') return false;
            if (!int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out numbers[i])) return false;
        }
        version = new SemanticVersion(numbers, prerelease);
        return true;
    }

    public static bool IsNewer(string? candidate, string? current) =>
        TryParse(candidate, out SemanticVersion? newer) && TryParse(current, out SemanticVersion? running)
        && newer!.CompareTo(running!) > 0;

    public int CompareTo(SemanticVersion? other)
    {
        if (other is null) return 1;
        int count = Math.Max(numbers.Length, other.numbers.Length);
        for (int i = 0; i < count; i++)
        {
            int left = i < numbers.Length ? numbers[i] : 0;
            int right = i < other.numbers.Length ? other.numbers[i] : 0;
            if (left != right) return left.CompareTo(right);
        }
        bool leftPre = prerelease.Length > 0;
        bool rightPre = other.prerelease.Length > 0;
        if (!leftPre && !rightPre) return 0;
        if (!leftPre) return 1;
        if (!rightPre) return -1;
        int shared = Math.Min(prerelease.Length, other.prerelease.Length);
        for (int i = 0; i < shared; i++)
        {
            int result = CompareIdentifier(prerelease[i], other.prerelease[i]);
            if (result != 0) return result;
        }
        return prerelease.Length.CompareTo(other.prerelease.Length);
    }

    private static int CompareIdentifier(string left, string right)
    {
        bool leftNumeric = left.All(char.IsAsciiDigit);
        bool rightNumeric = right.All(char.IsAsciiDigit);
        if (leftNumeric && rightNumeric)
        {
            if (left.Length != right.Length) return left.Length.CompareTo(right.Length);
            return string.CompareOrdinal(left, right);
        }
        if (leftNumeric) return -1;
        if (rightNumeric) return 1;
        return string.CompareOrdinal(left, right);
    }

    public override string ToString()
    {
        string core = string.Join('.', numbers);
        return prerelease.Length == 0 ? core : core + "-" + string.Join('.', prerelease);
    }
}
