using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace FlowOS.UI.E2E.Tests.Infrastructure.Help;

/// <summary>
/// The person and the data of a help capture, taken from the stand catalogue (FlowOS#11048, D9) instead of from FLOWOS_E2E_* variables.
/// A state is taken and reset to a new generation through the ops verbs (<c>flowos stand seed take|reset|state|release</c>), its account is read from <c>state</c>, and the session is minted through the
/// stand's signed door (the same call as scripts/tooling/stand-session.ps1) — no password exists anywhere in this path.
/// Secrets are read from the environment or ~/.flowos and are never printed or put in a message.
/// </summary>
public sealed partial class StandStates : IAsyncDisposable
{
    private static readonly TimeSpan DoorTimeout = TimeSpan.FromSeconds(30);

    private readonly string _stand;
    private readonly List<string> _held = [];

    public StandStates(string stand = "staging") => _stand = stand;

    /// <summary>Every account an ops <c>state</c> answer lists: the e-mails on the <c>accounts</c> line and on the indented lines that continue it, in the order the answer gives them.</summary>
    public static IReadOnlyList<string> Accounts(string stateOutput)
    {
        var emails = new List<string>();
        var inAccounts = false;
        foreach (var line in stateOutput.Split('\n'))
        {
            var text = line.Trim();
            if (AccountsLabel().IsMatch(text))
            {
                inAccounts = true;
                emails.AddRange(EmailPattern().Matches(text).Select(m => m.Value));
            }
            else if (inAccounts && EmailOnly().IsMatch(text))
            {
                emails.Add(text);
            }
            else
            {
                inAccounts = false;
            }
        }

        return emails;
    }

    /// <summary>The account a walk of this role signs in as: a student's walk takes the account named «student» when the state has both sides, any other walk the one named «host» or «teacher»; otherwise the first.</summary>
    public static string? AccountFor(string stateOutput, bool student)
    {
        var accounts = Accounts(stateOutput);
        var wanted = student ? new[] { "student" } : new[] { "host", "teacher" };
        return accounts.FirstOrDefault(a => wanted.Any(w => a.Split('@')[0].Contains(w, StringComparison.OrdinalIgnoreCase))) ?? accounts.FirstOrDefault();
    }

    /// <summary>Takes the state, resets it to a new generation when asked, and returns the account a capture signs in as. Release happens on dispose.</summary>
    public async Task<string> PrepareAsync(string state, bool reset, bool student) =>
        (await PrepareWithGenerationAsync(state, reset, student)).Email;

    /// <summary>The same as <see cref="PrepareAsync"/>, and also the generation the state ended on — what a take names, so a consumer knows which data its pictures show.</summary>
    public async Task<(string Email, string Generation)> PrepareWithGenerationAsync(string state, bool reset, bool student)
    {
        await RunAsync("take", state);
        _held.Add(state);
        if (reset)
            await RunAsync("reset", state);

        var answer = await RunAsync("state", state);
        var email = AccountFor(answer, student)
            ?? throw new InvalidOperationException($"the ops answer for stand state '{state}' lists no account — is the stand's catalogue reachable from this host?");
        return (email, GenerationOf(answer) ?? throw new InvalidOperationException($"the ops answer for stand state '{state}' names no generation"));
    }

    /// <summary>The generation an ops <c>state</c> answer names on its <c>generation</c> line, or null when it has none.</summary>
    public static string? GenerationOf(string stateOutput) =>
        stateOutput.Split('\n').Select(l => GenerationLine().Match(l.Trim())).FirstOrDefault(m => m.Success)?.Groups[1].Value;

    /// <summary>Mints a session for the account through the stand's signed door and returns its cookie.</summary>
    public static async Task<System.Net.Cookie> SessionCookieAsync(string baseUrl, string email)
    {
        var secret = ReadSecret("FLOWOS_STAND_SECRET", "stand-secret")
            ?? throw new InvalidOperationException("no stand secret: set FLOWOS_STAND_SECRET or put it in ~/.flowos/stand-secret");

        var normalized = email.Trim().ToLowerInvariant();
        var exp = TimeProvider.System.GetUtcNow().AddMinutes(30).ToUnixTimeSeconds();
        var sig = Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes($"{normalized}|{exp}")));
        var form = new Dictionary<string, string> { ["email"] = email, ["exp"] = exp.ToString(), ["sig"] = sig };
        var access = baseUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ? CloudflareAccess() : null;

        using var handler = new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false, CheckCertificateRevocationList = true };
        using var client = new HttpClient(handler) { Timeout = DoorTimeout };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("FlowOS-help-capture/1.0");

        // A deploy that is replacing the stand answers 5xx, 404 or an Access redirect (302) for a moment; a second and third try is what a person would do. A real refusal costs the same three tries and then says so.
        HttpResponseMessage response;
        var attempt = 0;
        while (true)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, $"{baseUrl.TrimEnd('/')}/account/stand-session") { Content = new FormUrlEncodedContent(form) };
            if (access is { } token)
            {
                request.Headers.Add("CF-Access-Client-Id", token.Id);
                request.Headers.Add("CF-Access-Client-Secret", token.Secret);
            }

            response = await client.SendAsync(request);
            if (response.StatusCode == HttpStatusCode.NoContent || ++attempt >= 3)
                break;
            response.Dispose();
            await Task.Delay(TimeSpan.FromSeconds(20));
        }

        if (response.StatusCode != HttpStatusCode.NoContent)
            throw new InvalidOperationException($"the stand refused the sign-in of '{email}': HTTP {(int)response.StatusCode}");

        var setCookie = response.Headers.TryGetValues("Set-Cookie", out var values)
            ? values.FirstOrDefault(v => v.StartsWith(".AspNetCore.", StringComparison.Ordinal) || v.StartsWith("FlowOS", StringComparison.Ordinal))
            : null;
        if (setCookie is null)
            throw new InvalidOperationException("the stand signed in but returned no session cookie");

        var pair = setCookie.Split(';')[0];
        var eq = pair.IndexOf('=');
        return new System.Net.Cookie(pair[..eq], pair[(eq + 1)..], "/", new Uri(baseUrl).Host);
    }

    /// <summary>The personal booking link token the stand derived for the booking a scenario names by label, or null without a stand secret.</summary>
    public static string? BookingLinkToken(string label) =>
        ReadSecret("FLOWOS_STAND_SECRET", "stand-secret") is { } secret ? FlowOS.Web.Seeding.StandBookingLink.Token(secret, label) : null;

    /// <summary>Resets a state that has no person to sign in as, on top of the state just prepared: take, reset to a new generation, release. An overlay holds a state only for the moment of its reset.</summary>
    public async Task OverlayAsync(string state, bool reset)
    {
        await RunAsync("take", state);
        _held.Add(state);
        if (reset)
            await RunAsync("reset", state);

        await ReleaseAsync(state);
    }

    /// <summary>Releases a state this run took, as soon as its articles are done: an agent may hold at most two at once.</summary>
    public async Task ReleaseAsync(string state)
    {
        if (!_held.Remove(state))
            return;

        try
        {
            await RunAsync("release", state);
        }
        catch (InvalidOperationException)
        {
            // A release that fails leaves the claim to expire by its TTL; it must not hide the capture's own findings, which are reported only at the end of the run.
        }
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var state in _held)
        {
            try
            {
                await RunAsync("release", state);
            }
            catch (InvalidOperationException)
            {
                // A release that fails leaves the claim to expire by its TTL; it must not hide the capture's own result.
            }
        }
    }

    private async Task<string> RunAsync(string verb, string state)
    {
        // The stand's door answers 404/502 for a moment around its own restarts. A verb that failed because the DOOR refused or could not be reached is tried again (twice more); one that failed for any other reason —
        // a state another agent holds, a state that does not exist — is not, because a second try would say the same thing.
        for (var attempt = 1; ; attempt++)
        {
            var info = new ProcessStartInfo("flowos") { RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (var arg in new[] { "stand", "seed", verb, state, "--stand", _stand })
                info.ArgumentList.Add(arg);

            using var process = Process.Start(info) ?? throw new InvalidOperationException("flowos could not be started");
            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();
            var text = await output;
            var errorText = await error;
            if (process.ExitCode == 0)
                return text;

            var message = $"`flowos stand seed {verb} {state}` failed (exit {process.ExitCode}): {errorText.Trim()} {text.Trim()}".Trim();
            if (attempt >= 3 || !DoorTrouble(message))
                throw new InvalidOperationException(message);

            await Task.Delay(TimeSpan.FromSeconds(30));
        }
    }

    private static bool DoorTrouble(string message) =>
        message.Contains("the door", StringComparison.OrdinalIgnoreCase) || message.Contains("unavailable", StringComparison.OrdinalIgnoreCase)
        // The edge or a restarting container answered an HTML page where the door answers JSON.
        || message.Contains("invalid start of a value", StringComparison.OrdinalIgnoreCase)
        // The daemon could not tell which session asks: it has just restarted, or the CLI did not reach it within its start-up budget on a loaded host.
        || message.Contains("cannot be attributed to a session", StringComparison.OrdinalIgnoreCase);

    private static string? ReadSecret(string variable, string file)
    {
        var value = Environment.GetEnvironmentVariable(variable);
        if (!string.IsNullOrWhiteSpace(value))
            return value.Trim();

        var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".flowos", file);
        return File.Exists(path) ? File.ReadAllText(path).Trim() : null;
    }

    /// <summary>The Cloudflare Access headers for requests to the stand over https, or null when none are configured or the stand is not https. Meant for the stand's own host only, never for a third party.</summary>
    public static IReadOnlyDictionary<string, string>? AccessHeaders(string baseUrl) =>
        baseUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase) && CloudflareAccess() is { } token
            ? new Dictionary<string, string> { ["CF-Access-Client-Id"] = token.Id, ["CF-Access-Client-Secret"] = token.Secret }
            : null;

    // The Cloudflare Access service token of a staging host: FLOWOS_CF_ACCESS_ID / _SECRET, or ~/.flowos/cf-access as two raw lines (id, then secret).
    private static (string Id, string Secret)? CloudflareAccess()
    {
        var id = Environment.GetEnvironmentVariable("FLOWOS_CF_ACCESS_ID");
        var secret = Environment.GetEnvironmentVariable("FLOWOS_CF_ACCESS_SECRET");
        if (!string.IsNullOrWhiteSpace(id) && !string.IsNullOrWhiteSpace(secret))
            return (id.Trim(), secret.Trim());

        var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".flowos", "cf-access");
        if (!File.Exists(path))
            return null;

        var lines = File.ReadAllLines(path).Select(l => l.Trim()).Where(l => l.Length > 0).ToArray();
        return lines.Length >= 2 && !lines[0].Contains('=') && !lines[0].Contains(':') ? (lines[0], lines[1]) : null;
    }

    [GeneratedRegex(@"^generation\s+(\S+)")]
    private static partial Regex GenerationLine();

    [GeneratedRegex(@"[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}")]
    private static partial Regex EmailPattern();

    [GeneratedRegex(@"^accounts(\s|:|$)")]
    private static partial Regex AccountsLabel();

    [GeneratedRegex(@"^[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}$")]
    private static partial Regex EmailOnly();
}
