using System.Globalization;

namespace FlowOS.Web.Scheduling;

/// <summary>
/// #3058 — the one place that knows what "19:00" means.
///
/// Slot instants were stored as local wall-time LABELLED UTC (<c>DateTimeStyles.AssumeUniversal</c> on
/// the admin's input) and rendered with <c>DateTimeOffset.ToLocalTime()</c>, which in Blazor Server runs
/// on the SERVER. On the staging container (<c>TZ</c> unset → UTC) that render is a no-op, so the two
/// errors cancelled exactly on screen and the defect was invisible where anyone was looking.
///
/// It is <b>not</b> invisible everywhere, and that is worth stating because it will be mistaken for a
/// regression: on a developer machine in Kyiv the read half shifts and nothing cancels — verified live,
/// a slot stored <c>2026-07-17 05:02:53Z</c> renders as <c>08:02</c>. So local runs have shown classes
/// three hours late all along.
///
/// <para><b>Owner ruling (2026-07-19):</b> store true UTC, render in the viewer's local time — and
/// explicitly do <i>not</i> build multi-timezone machinery, because in practice everyone is in one zone.
/// That is why this is a single configured zone rather than a per-tenant lookup threaded through forty
/// render sites: while one zone holds, "the studio's zone" and "the viewer's zone" are the same answer,
/// and the simpler one is the one that cannot drift out of sync with itself.</para>
///
/// <para><see cref="FlowOS.Modules.Platform.Domain.Tenants.Tenant.TimeZoneId"/> already exists per tenant
/// and is the right home when a second zone becomes real. It is deliberately not used here yet: reading
/// it correctly means resolving the tenant at every display site, which is the machinery the ruling
/// declined. When that day comes, this class is the seam to change — nothing else calls
/// <c>ToLocalTime()</c> on a slot any more.</para>
/// </summary>
public sealed class StudioTime
{
    /// <summary>Kyiv, because that is where the studios are. Overridable via <c>Scheduling:TimeZoneId</c>.</summary>
    public const string DefaultTimeZoneId = "Europe/Kyiv";

    private readonly TimeZoneInfo _zone;

    public StudioTime(IConfiguration configuration)
    {
        var id = configuration["Scheduling:TimeZoneId"];
        _zone = Resolve(string.IsNullOrWhiteSpace(id) ? DefaultTimeZoneId : id);
    }

    public string Id => _zone.Id;

    /// <summary>
    /// Renders a true UTC instant for a human. Replaces <c>ToLocalTime()</c>, which answered with the
    /// SERVER's zone — the wrong question on a server that is deliberately UTC.
    /// </summary>
    public DateTimeOffset ToDisplay(DateTimeOffset utc) => TimeZoneInfo.ConvertTime(utc, _zone);

    /// <summary>
    /// Reads what an admin typed as a wall-clock time in the studio's zone and converts it to a true
    /// instant. This is the half that was mislabelling: <c>AssumeUniversal</c> asserted the typed text
    /// was already UTC, which made "19:00" mean 19:00Z instead of 16:00Z in summer Kyiv.
    /// </summary>
    public bool TryParseWallClock(string? text, out DateTimeOffset utc)
    {
        utc = default;
        if (!DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var wall))
            return false;

        // An input that already carried an offset is an instant, not wall time — respect it rather than
        // re-interpreting it and shifting it a second time.
        if (DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var explicitOffset)
            && text?.IndexOfAny(['Z', '+']) >= 0)
        {
            utc = explicitOffset.ToUniversalTime();
            return true;
        }

        var unspecified = DateTime.SpecifyKind(wall, DateTimeKind.Unspecified);
        utc = new DateTimeOffset(unspecified, _zone.GetUtcOffset(unspecified)).ToUniversalTime();
        return true;
    }

    /// <summary>
    /// The offset in force at a given instant. The migration needs this PER ROW: Kyiv is +3 in summer and
    /// +2 in winter, and the existing rows already span both, so a constant would corrupt half of them.
    /// </summary>
    public TimeSpan OffsetAt(DateTime wallClock) => _zone.GetUtcOffset(wallClock);

    private static TimeZoneInfo Resolve(string id)
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(id);
        }
        catch (TimeZoneNotFoundException)
        {
            // Failing loudly here would take the whole app down over a config typo; falling back to UTC
            // silently would reinstate exactly the bug this class exists to end. Name it and carry on
            // with the intended default, which is right for every studio that exists today.
            return TimeZoneInfo.FindSystemTimeZoneById(DefaultTimeZoneId);
        }
    }
}
