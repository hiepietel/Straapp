namespace Straapp.Application.Heatmap;

/// <summary>Which of the athlete's activities the heatmap shows.</summary>
/// <param name="From">First local day included; null for no lower bound.</param>
/// <param name="To">Last local day included; null for no upper bound.</param>
/// <param name="SportTypes">Strava sport types; empty for all of them.</param>
/// <param name="GearIds">Gear; empty for all, with or without gear.</param>
public sealed record HeatmapFilter(
    DateOnly? From = null, DateOnly? To = null, IReadOnlyList<string>? SportTypes = null, IReadOnlyList<string>? GearIds = null)
{
    public bool IncludesDay(DateOnly day) => (From is not { } from || day >= from) && (To is not { } to || day <= to);

    /// <summary>The same for two filters that pick the same activities, whatever order their lists are in.</summary>
    public string Key =>
        string.Join('\n', $"{From:O}", $"{To:O}", Sorted(SportTypes), Sorted(GearIds));

    private static string Sorted(IReadOnlyList<string>? values) =>
        string.Join('\t', (values ?? []).Distinct().Order(StringComparer.Ordinal).Select(Uri.EscapeDataString));
}
