namespace Straapp.Application.Sync;

/// <summary>The "Sync" config section.</summary>
public sealed class SyncOptions
{
    public const string SectionName = "Sync";

    /// <summary>Whether the API syncs on its own; off, a sync only starts when asked for.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>How long after one scheduled sync started the next one does.</summary>
    public double IntervalHours { get; set; } = 6;
}
