using System;
using System.Globalization;

/// <summary>Formats large gameplay values with compact suffixes or scientific notation.</summary>
public static class LargeNumberFormatter
{
    private static readonly string[] Suffixes = { "", "K", "M", "B", "T", "Qa", "Qi", "Sx", "Sp", "Oc", "No", "Dc", "Ud", "Dd", "Td", "Qad", "Qid", "Sxd", "Spd", "Ocd", "Nod", "Vg", "Uvg", "Dvg", "Tvg", "Qavg", "Qivg", "Sxvg", "Spvg", "Ocvg", "Novg" };

    /// <summary>Returns a readable representation of a potentially very large numeric value.</summary>
    public static string Format(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value)) return value.ToString(CultureInfo.InvariantCulture);
        var magnitude = Math.Abs(value);
        if (magnitude < 1000d) return value.ToString("#,0.##", CultureInfo.InvariantCulture);
        var suffixIndex = (int)Math.Floor(Math.Log10(magnitude) / 3d);
        if (suffixIndex < Suffixes.Length)
        {
            var scaledValue = value / Math.Pow(1000d, suffixIndex);
            if (Math.Abs(scaledValue) >= 999.995d && suffixIndex + 1 < Suffixes.Length)
            {
                suffixIndex++;
                scaledValue /= 1000d;
            }
            return string.Format(CultureInfo.InvariantCulture, "{0:0.##}{1}", scaledValue, Suffixes[suffixIndex]);
        }
        return value.ToString("0.##E+0", CultureInfo.InvariantCulture);
    }
}
