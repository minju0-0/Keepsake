using System.Globalization;

namespace Keepsake.Common;

/// <summary>Formatting and ARIA attribute helpers kept out of Razor markup.</summary>
public static class Labels
{
    public static string On(bool value) => value ? "true" : "false";

    public static string Count(int count, string singular, string plural) =>
        count == 1 ? $"1 {singular}" : $"{count} {plural}";
}

/// <summary>Asia/Manila (UTC+8) date and time formatters matching database streak boundaries.</summary>
public static class Dates
{
    private static readonly TimeZoneInfo ManilaZone = ResolveManilaTimeZone();

    public static DateTimeOffset ToManila(DateTimeOffset utc) =>
        TimeZoneInfo.ConvertTime(utc, ManilaZone);

    public static string ManilaGreetingPeriod(DateTimeOffset utc) => ToManila(utc).Hour switch
    {
        < 12 => "Good morning",
        < 18 => "Good afternoon",
        _ => "Good evening"
    };

    public static string ShortDate(DateTimeOffset? utc, string emptyText = "No entries yet")
    {
        if (utc is null) return emptyText;
        var local = ToManila(utc.Value);
        return local.ToString("MMM d, yyyy", CultureInfo.InvariantCulture);
    }

    public static string ShortDateTime(DateTimeOffset? utc, string emptyText = "Never")
    {
        if (utc is null) return emptyText;
        var local = ToManila(utc.Value);
        return local.ToString("MMM d, yyyy · h:mm tt", CultureInfo.InvariantCulture);
    }

    private static TimeZoneInfo ResolveManilaTimeZone()
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById("Asia/Manila"); }
        catch { return TimeZoneInfo.CreateCustomTimeZone("Asia/Manila", TimeSpan.FromHours(8), "Philippine Standard Time", "PHT"); }
    }
}

public static class Files
{
    public static string FormatSize(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} B",
        < 1024 * 1024 => $"{bytes / 1024.0:F0} KB",
        _ => $"{bytes / (1024.0 * 1024.0):F1} MB"
    };
}
