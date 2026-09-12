namespace Clipwell.Core;

/// <summary>How long non-pinned items are kept before being pruned.</summary>
public enum Retention
{
    OneDay = 1,
    ThreeDays = 3,
    SevenDays = 7,
    TwoWeeks = 14,
    Forever = 0,
}

public static class RetentionExtensions
{
    public static readonly Retention[] All =
    {
        Retention.OneDay, Retention.ThreeDays, Retention.SevenDays,
        Retention.TwoWeeks, Retention.Forever,
    };

    /// <summary>Maximum age, or null for "keep forever".</summary>
    public static TimeSpan? MaxAge(this Retention retention) =>
        retention == Retention.Forever ? null : TimeSpan.FromDays((int)retention);

    public static string Title(this Retention retention) => retention switch
    {
        Retention.OneDay => L.Get("ret.1d"),
        Retention.ThreeDays => L.Get("ret.3d"),
        Retention.SevenDays => L.Get("ret.7d"),
        Retention.TwoWeeks => L.Get("ret.14d"),
        _ => L.Get("ret.forever"),
    };
}

/// <summary>The slice of the settings the history store cares about.</summary>
public interface IStoreSettings
{
    Retention Retention { get; }
    int MaxItems { get; }

    /// <summary>Raised when retention or the item cap changes, so the store can
    /// prune right away instead of waiting for its timer.</summary>
    event EventHandler? Changed;
}

/// <summary>Encodes raw clipboard image bytes into a PNG file. Implemented by
/// the Windows layer (WPF codecs); stubbed in tests.</summary>
public interface IImageEncoder
{
    /// <summary>Returns false if the bytes could not be decoded, in which case
    /// the store writes them verbatim.</summary>
    bool WritePng(byte[] source, string destinationPath);
}
