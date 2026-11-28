namespace FlowOS.UI.E2E.Tests.Infrastructure.Help;

/// <summary>
/// #11635 — a page the stand or its edge answered with an error says nothing about an article. It is waited for and asked
/// again; what still fails is reported as the stand being unavailable, apart from the findings.
/// </summary>
public sealed class StandOutage(Func<TimeSpan, Task> wait)
{
    // Long enough, together, for the restart a deploy does to the stand.
    public static readonly IReadOnlyList<TimeSpan> Waits = [TimeSpan.FromSeconds(20), TimeSpan.FromSeconds(40), TimeSpan.FromSeconds(60)];

    private bool _down;

    /// <summary>5xx: the application's own failures and the edge's (a 502, and the 530 a tunnel error 1033 is served with).</summary>
    public static bool IsErrorStatus(int status) => status >= 500;

    /// <summary>
    /// <paramref name="open"/> opens the page and returns what answered instead of it, or null when the page is there. Once a
    /// page has used up every wait, the following ones are asked once each until one opens again, so a stand that stays
    /// down does not cost the whole run those waits at every step.
    /// </summary>
    public async Task<string?> OpenAsync(Func<Task<string?>> open)
    {
        var error = await open();
        for (var attempt = 0; error is not null && !_down && attempt < Waits.Count; attempt++)
        {
            await wait(Waits[attempt]);
            error = await open();
        }

        _down = error is not null;
        return error;
    }
}
