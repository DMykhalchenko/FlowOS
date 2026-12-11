// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.Integrations.Application.PlatformAdmin;
using FlowOS.Modules.Integrations.Domain.Enums;
using FlowOS.Modules.Notifications.Application.PlatformAdmin;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Payments.Application.PlatformAdmin;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.PlatformAdmin;
using FlowOS.Modules.Platform.Application.PlatformAdmin.Connections;
using FlowOS.Modules.Platform.Application.SignInProviders;
using FlowOS.Modules.Platform.Domain.SignInProviders;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace FlowOS.Web.Platform;

/// <summary>The six outside services of the table on <c>/platform/integrations</c> (board PlatformIntegrations, DEC-321 D37-I1), in its order.</summary>
public enum PlatformProvider
{
    Monobank,
    LiqPay,
    Sms,
    Telegram,
    Google,
    Facebook,
}

/// <summary>
/// One row of the table and its card. A key or secret is not on this type, so no render of it can show one (DEC-321): the key appears
/// only as the date it stops working, written in configuration by whoever issued it.
/// </summary>
/// <param name="ActivityKnown">False when the read of the row's activity failed: the row says «невідомо», never «працює».</param>
/// <param name="LastEventAtUtc">The newest recorded event; null when none was recorded.</param>
/// <param name="FailuresIn24h">Recorded failures of the last 24 hours; null when the service's failures are not recorded at all (SMS, Facebook).</param>
/// <param name="SignIn">The platform's flag and the spaces' flags for a sign-in provider; null for a service that is not one.</param>
/// <param name="KeyExpiresOn">The date the key stops working, from configuration; null when nobody wrote one.</param>
public sealed record PlatformProviderView(
    PlatformProvider Provider,
    bool ActivityKnown,
    DateTimeOffset? LastEventAtUtc,
    int? FailuresIn24h,
    SignInProviderState? SignIn,
    DateOnly? KeyExpiresOn)
{
    public PlatformProviderState State => this switch
    {
        { ActivityKnown: false } => PlatformProviderState.Unknown,
        { SignIn.Verified: false } => PlatformProviderState.NotVerified,
        { FailuresIn24h: > 0 } => PlatformProviderState.Failing,
        { LastEventAtUtc: null } => PlatformProviderState.Quiet,
        _ => PlatformProviderState.Working,
    };
}

public enum PlatformProviderState
{
    Working,
    Failing,
    Quiet,
    NotVerified,
    Unknown,
}

/// <summary>The dates keys stop working, written by whoever issued them: <c>PlatformIntegrations:KeyExpiresOn:Monobank = 2027-03-02</c>.</summary>
public sealed class PlatformIntegrationsOptions
{
    public const string SectionName = "PlatformIntegrations";

    public Dictionary<PlatformProvider, DateOnly> KeyExpiresOn { get; init; } = [];

    /// <summary>The price of one SMS in hryvnias (<c>PlatformIntegrations:SmsPricePerMessage</c>), which turns the balance into days.</summary>
    public decimal? SmsPricePerMessage { get; init; }
}

/// <summary>The answer to «Позначити перевіреним» / «Зняти перевірку»: the error code of a refusal, or none.</summary>
public sealed record SignInVerificationResult(bool Succeeded, string? ErrorCode)
{
    public static readonly SignInVerificationResult Ok = new(true, null);

    public static SignInVerificationResult Fail(string code) => new(false, code);
}

public interface IPlatformProvidersClient
{
    Task<OperabilitySection<IReadOnlyList<PlatformProviderView>>> GetProvidersAsync(OperatorContext @operator, CancellationToken cancellationToken);

    Task<SignInVerificationResult> MarkVerifiedAsync(OperatorContext @operator, SignInProviderKind provider, string reason, CancellationToken cancellationToken);

    Task<SignInVerificationResult> WithdrawAsync(OperatorContext @operator, SignInProviderKind provider, string reason, CancellationToken cancellationToken);

    /// <summary>«Перевірити зʼєднання»: null when the check itself could not be run (the audit write failed), which the page names as unexpected.</summary>
    Task<ConnectionCheckResult?> CheckConnectionAsync(OperatorContext @operator, ConnectionCheckTarget target, CancellationToken cancellationToken);

    /// <summary>
    /// The SMS row's «баланс ≈ N днів», read after the table is drawn (#12605): within <see cref="PlatformProvidersClient.SmsRunwayBudget"/>,
    /// else <see cref="SmsRunway.Unavailable"/>; <see cref="SmsRunway.Unknown"/> when no SMS key is configured.
    /// </summary>
    Task<SmsRunway> GetSmsRunwayAsync(OperatorContext @operator, CancellationToken cancellationToken);
}

/// <summary>
/// Composes the table from what each module RECORDED (DEC-321, #7585): payments for monobank and LiqPay, notification deliveries for the
/// Telegram bot, the integration event log for Google, the issued codes for SMS, and the platform's sign-in flags. Every read is its own
/// scope (ADR-0014) and fails on its own, so one module's outage leaves its row «невідомо» and the other rows standing. The table makes no
/// live call: the SMS balance is a separate read the page starts after drawing it (#12605), held for a few minutes by the reader and cut
/// off after two seconds; «Перевірити зʼєднання» asks a service only when pressed.
/// </summary>
public sealed class PlatformProvidersClient : IPlatformProvidersClient
{
    public static readonly TimeSpan FailureWindow = TimeSpan.FromHours(24);

    /// <summary>How long the page waits for the SMS balance (owner 2026-12-11, #12605): past it the row says the balance could not be read.</summary>
    public static readonly TimeSpan SmsRunwayBudget = TimeSpan.FromSeconds(2);

    // Not a domain code: the page shows the shared «something went wrong» line for it.
    public const string UnexpectedError = "platform.providers.unexpected";

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _clock;
    private readonly IOptions<PlatformIntegrationsOptions> _options;
    private readonly ILogger<PlatformProvidersClient> _logger;

    public PlatformProvidersClient(
        IServiceScopeFactory scopeFactory, TimeProvider clock, IOptions<PlatformIntegrationsOptions> options, ILogger<PlatformProvidersClient> logger)
    {
        _scopeFactory = scopeFactory;
        _clock = clock;
        _options = options;
        _logger = logger;
    }

    public async Task<OperabilitySection<IReadOnlyList<PlatformProviderView>>> GetProvidersAsync(
        OperatorContext @operator, CancellationToken cancellationToken)
    {
        var since = _clock.GetUtcNow() - FailureWindow;

        IReadOnlyList<SignInProviderState> signIn;
        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            signIn = await scope.ServiceProvider.GetRequiredService<GetSignInProvidersForOperatorHandler>()
                .HandleAsync(new GetSignInProvidersForOperatorQuery(@operator), cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The flags decide the state of three rows; without them the table would say «працює» about a door that shows no button.
            _logger.LogError(ex, "Reading the sign-in provider flags for the platform providers table failed");
            return OperabilitySection<IReadOnlyList<PlatformProviderView>>.Unknown();
        }

        var rows = new List<PlatformProviderView>();
        foreach (var provider in Enum.GetValues<PlatformProvider>())
        {
            var activity = await TryActivityAsync(@operator, provider, since, cancellationToken).ConfigureAwait(false);
            var flags = SignInKindOf(provider) is { } kind ? signIn.FirstOrDefault(s => s.Provider == kind) : null;
            rows.Add(new PlatformProviderView(
                provider,
                activity.Known,
                activity.LastEventAtUtc,
                activity.Failures,
                flags,
                _options.Value.KeyExpiresOn.TryGetValue(provider, out var expires) ? expires : null));
        }

        return OperabilitySection<IReadOnlyList<PlatformProviderView>>.Ok(rows);
    }

    public Task<SignInVerificationResult> MarkVerifiedAsync(
        OperatorContext @operator, SignInProviderKind provider, string reason, CancellationToken cancellationToken)
        => ActAsync(handler => handler.MarkVerifiedAsync(new MarkSignInProviderVerifiedCommand(@operator, provider, reason), cancellationToken));

    public Task<SignInVerificationResult> WithdrawAsync(
        OperatorContext @operator, SignInProviderKind provider, string reason, CancellationToken cancellationToken)
        => ActAsync(handler => handler.WithdrawAsync(new WithdrawSignInProviderVerificationCommand(@operator, provider, reason), cancellationToken));

    public async Task<ConnectionCheckResult?> CheckConnectionAsync(
        OperatorContext @operator, ConnectionCheckTarget target, CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            return await scope.ServiceProvider.GetRequiredService<CheckProviderConnectionHandler>()
                .HandleAsync(new CheckProviderConnectionCommand(@operator, target), cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Checking the connection to {Target} failed", target);
            return null;
        }
    }

    /// <summary>The services «Перевірити зʼєднання» can ask (owner 2026-12-11): none for LiqPay, Google and Facebook.</summary>
    public static ConnectionCheckTarget? CheckTargetOf(PlatformProvider provider) => provider switch
    {
        PlatformProvider.Monobank => ConnectionCheckTarget.Monobank,
        PlatformProvider.Sms => ConnectionCheckTarget.Sms,
        PlatformProvider.Telegram => ConnectionCheckTarget.Telegram,
        _ => null,
    };

    internal static SignInProviderKind? SignInKindOf(PlatformProvider provider) => provider switch
    {
        PlatformProvider.Telegram => SignInProviderKind.Telegram,
        PlatformProvider.Google => SignInProviderKind.Google,
        PlatformProvider.Facebook => SignInProviderKind.Facebook,
        _ => null,
    };

    private async Task<SignInVerificationResult> ActAsync(Func<SignInProviderVerificationHandler, Task> act)
    {
        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            await act(scope.ServiceProvider.GetRequiredService<SignInProviderVerificationHandler>()).ConfigureAwait(false);
            return SignInVerificationResult.Ok;
        }
        catch (InvalidOperationException ex) when (ex.Message.StartsWith("sign_in_provider.", StringComparison.Ordinal))
        {
            return SignInVerificationResult.Fail(ex.Message);
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            // Another module's code (an operator identity, a tenant rule): the page names it as unexpected, the circuit survives.
            return SignInVerificationResult.Fail(ex.Message);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Changing the verification of a sign-in provider failed");
            return SignInVerificationResult.Fail(UnexpectedError);
        }
    }

    private async Task<(bool Known, DateTimeOffset? LastEventAtUtc, int? Failures)> TryActivityAsync(
        OperatorContext @operator, PlatformProvider provider, DateTimeOffset since, CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var services = scope.ServiceProvider;
            ProviderActivity? activity = provider switch
            {
                PlatformProvider.Monobank => await PaymentAsync(services, @operator, PaymentProvider.Monobank, since, cancellationToken).ConfigureAwait(false),
                PlatformProvider.LiqPay => await PaymentAsync(services, @operator, PaymentProvider.LiqPay, since, cancellationToken).ConfigureAwait(false),
                PlatformProvider.Telegram => await services.GetRequiredService<GetChannelActivityForOperatorHandler>()
                    .HandleAsync(new GetChannelActivityForOperatorQuery(@operator, NotificationChannel.Telegram, since), cancellationToken).ConfigureAwait(false),
                PlatformProvider.Google => await services.GetRequiredService<GetProviderActivityForOperatorHandler>()
                    .HandleAsync(new GetProviderActivityForOperatorQuery(@operator, ExternalProvider.Google, since), cancellationToken).ConfigureAwait(false),
                _ => null,
            };

            if (activity is not null)
                return (true, activity.LastEventAtUtc, activity.FailuresInWindow);

            // SMS: a code issued is recorded, a send the provider refused is not. Facebook: sign-in through it is only logged.
            var lastSms = provider is PlatformProvider.Sms
                ? await services.GetRequiredService<GetSmsLastIssuedForOperatorHandler>()
                    .HandleAsync(new GetSmsLastIssuedForOperatorQuery(@operator), cancellationToken).ConfigureAwait(false)
                : null;
            return (true, lastSms, null);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Reading the activity of {Provider} for the platform providers table failed", provider);
            return (false, null, null);
        }
    }

    public async Task<SmsRunway> GetSmsRunwayAsync(OperatorContext @operator, CancellationToken cancellationToken)
    {
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        budget.CancelAfter(SmsRunwayBudget);
        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            return await scope.ServiceProvider.GetRequiredService<GetSmsRunwayForOperatorHandler>()
                .HandleAsync(new GetSmsRunwayForOperatorQuery(@operator, _clock.GetUtcNow(), _options.Value.SmsPricePerMessage), budget.Token)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (budget.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning("The SMS balance did not come within {Budget} for the platform providers table", SmsRunwayBudget);
            return SmsRunway.Unavailable;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Reading the SMS balance for the platform providers table failed");
            return SmsRunway.Unavailable;
        }
    }

    private static Task<ProviderActivity> PaymentAsync(
        IServiceProvider services, OperatorContext @operator, PaymentProvider provider, DateTimeOffset since, CancellationToken cancellationToken)
        => services.GetRequiredService<GetPaymentProviderActivityForOperatorHandler>()
            .HandleAsync(new GetPaymentProviderActivityForOperatorQuery(@operator, provider, since), cancellationToken);
}
