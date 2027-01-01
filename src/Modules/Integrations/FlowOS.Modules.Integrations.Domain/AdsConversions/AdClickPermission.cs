// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Integrations.Domain.AdsConversions;

/// <summary>
/// A visitor's form sent to one recipient while the switch was on, with the two things FlowOS keeps for it: the ad click mark and the browser's user agent
/// (DEC-456, #13976, rules 3 and 6). A row exists only after the form and only until <see cref="ExpiresAt"/>: an open page
/// and a switch that is off leave nothing. The recipient is the owner of the row, so the two shapes are two aggregates, as the connections are.
/// Neither value is put on an event or in a log.
/// </summary>
public abstract class AdClickPermission
{
    public const int UserAgentMaxLength = 512;

    // Meta refuses an older event.
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(7);

    /// <summary>A random number the visitor's own browser keeps. It names no person.</summary>
    public Guid VisitorKey { get; private set; }

    public string ClickMark { get; private set; } = string.Empty;
    public string? UserAgent { get; private set; }
    public DateTimeOffset GivenAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }

    public bool IsCurrent(DateTimeOffset now) => now < ExpiresAt;

    /// <summary>Records the click; a later click of the same visitor replaces the mark and starts the seven days again.</summary>
    public void Give(MetaClickMark clickMark, string? userAgent, DateTimeOffset now)
    {
        // default(MetaClickMark) never went through FromClick.
        if (string.IsNullOrEmpty(clickMark.Value))
            throw new InvalidOperationException("ads_conversions.click_id_invalid");

        ClickMark = clickMark.Value;
        UserAgent = string.IsNullOrWhiteSpace(userAgent) ? null : userAgent[..Math.Min(userAgent.Length, UserAgentMaxLength)];
        GivenAt = now;
        ExpiresAt = now + Lifetime;
    }

    private protected void For(Guid visitorKey)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(visitorKey, Guid.Empty);
        VisitorKey = visitorKey;
    }
}
