using System.Globalization;

namespace Clipwave.Core.Updates;

/// <summary>
/// Semver used by the updater: <c>1.2.3</c> or <c>1.2.3-beta.1</c>, optional leading "v".
/// Build metadata (<c>+sha</c>) is accepted and ignored, as semver requires.
/// </summary>
public sealed record UpdateVersion(int Major, int Minor, int Patch, string? Prerelease = null) : IComparable<UpdateVersion>
{
    public static bool TryParse(string? text, out UpdateVersion version)
    {
        version = null!;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var span = text.Trim();
        if (span[0] is 'v' or 'V')
        {
            span = span[1..];
        }

        var plus = span.IndexOf('+');
        if (plus >= 0)
        {
            span = span[..plus];
        }

        string? prerelease = null;
        var dash = span.IndexOf('-');
        if (dash >= 0)
        {
            prerelease = span[(dash + 1)..];
            span = span[..dash];
            if (prerelease.Length == 0)
            {
                return false;
            }
        }

        var parts = span.Split('.');
        if (parts.Length != 3)
        {
            return false;
        }

        if (!TryPart(parts[0], out var major) || !TryPart(parts[1], out var minor) || !TryPart(parts[2], out var patch))
        {
            return false;
        }

        version = new UpdateVersion(major, minor, patch, prerelease);
        return true;
    }

    public static UpdateVersion Parse(string text) =>
        TryParse(text, out var version)
            ? version
            : throw new FormatException($"Invalid update version: '{text}'");

    /// <summary>Maps an assembly version (0.2.0.0) to the three-part update version.</summary>
    public static UpdateVersion FromAssemblyVersion(Version version) =>
        new(version.Major, version.Minor, Math.Max(0, version.Build));

    public int CompareTo(UpdateVersion? other)
    {
        if (other is null)
        {
            return 1;
        }

        var result = Major.CompareTo(other.Major);
        if (result != 0)
        {
            return result;
        }

        result = Minor.CompareTo(other.Minor);
        if (result != 0)
        {
            return result;
        }

        result = Patch.CompareTo(other.Patch);
        return result != 0 ? result : ComparePrerelease(Prerelease, other.Prerelease);
    }

    public bool IsNewerThan(UpdateVersion other) => CompareTo(other) > 0;

    public override string ToString() =>
        Prerelease is null
            ? string.Create(CultureInfo.InvariantCulture, $"{Major}.{Minor}.{Patch}")
            : string.Create(CultureInfo.InvariantCulture, $"{Major}.{Minor}.{Patch}-{Prerelease}");

    /// <summary>Semver §11: numeric identifiers compare numerically, numeric is lower than
    /// alphanumeric, a shorter identifier list is lower, and a release beats any prerelease.</summary>
    private static int ComparePrerelease(string? left, string? right)
    {
        if (left is null && right is null)
        {
            return 0;
        }

        if (left is null)
        {
            return 1;
        }

        if (right is null)
        {
            return -1;
        }

        var leftParts = left.Split('.');
        var rightParts = right.Split('.');
        for (var i = 0; i < Math.Min(leftParts.Length, rightParts.Length); i++)
        {
            var x = leftParts[i];
            var y = rightParts[i];
            var xNumeric = int.TryParse(x, NumberStyles.None, CultureInfo.InvariantCulture, out var xValue);
            var yNumeric = int.TryParse(y, NumberStyles.None, CultureInfo.InvariantCulture, out var yValue);

            int result;
            if (xNumeric && yNumeric)
            {
                result = xValue.CompareTo(yValue);
            }
            else if (xNumeric)
            {
                result = -1;
            }
            else if (yNumeric)
            {
                result = 1;
            }
            else
            {
                result = string.CompareOrdinal(x, y);
            }

            if (result != 0)
            {
                return result;
            }
        }

        return leftParts.Length.CompareTo(rightParts.Length);
    }

    private static bool TryPart(string text, out int value) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value) && value >= 0;
}
