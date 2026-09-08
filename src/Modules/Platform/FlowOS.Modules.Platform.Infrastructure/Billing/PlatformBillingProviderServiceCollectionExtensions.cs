// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.Billing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FlowOS.Modules.Platform.Infrastructure.Billing;

/// <summary>
/// The acquirer platform billing runs through (#5031), selected by <c>PlatformBilling:Provider</c> —
/// <c>liqpay</c> by default, <c>monobank</c> since #5162.
/// </summary>
/// <remarks>
/// One acquirer is a single point of failure for every hryvnia FlowOS collects, and on 2026-09-03 it stopped
/// being hypothetical: the LiqPay merchant was refused activation, the refusal stated as final. A second
/// approved acquirer would not have restored billing on its own, because the composition root named one
/// implementation directly. So
/// the deliverable here is the SELECTION, not a second acquirer: adding one is a case in <see
/// cref="AddPlatformBillingProvider"/> plus its four classes, and no change to the commands that charge.
///
/// An acquirer is four seams, not one — the request signer (<see cref="IBillingProvider"/>), the callback
/// verifier (<see cref="IBillingSignatureVerifier"/>), the transport that posts a server-side charge (<see
/// cref="IBillingHttpTransport"/>) and the translator that reads its callbacks (<see
/// cref="IBillingCallbackTranslator"/>, #5041). They are selected together because a half-swapped set is
/// worse than either whole one: it signs with acquirer A and validates acquirer B's callbacks, which fails
/// as an unexplained rejection of every real payment rather than as a refusal to boot.
///
/// Its own extension rather than a private method in <c>AddPlatformInfrastructure</c>, for the reason
/// <c>AddPrivacyExportStore</c> is one: the selection has a fail-fast rule worth testing on its own, and
/// reaching it through the whole module's registration would mean standing up Identity and OpenIddict to
/// assert a one-word configuration mistake.
/// </remarks>
public static class PlatformBillingProviderServiceCollectionExtensions
{
    // One entry per acquirer — the name as it is written back into the options, and the registration
    // that wires its three seams. Matching is case-insensitive by the comparison below, NOT by every
    // constant happening to be authored lowercase, which a `switch` on a lowercased input would have
    // depended on silently.
    private static readonly (string Name, Action<IServiceCollection> Register)[] Acquirers =
    [
        (PlatformBillingProviders.LiqPay, AddLiqPay),
        (PlatformBillingProviders.Monobank, AddMonobank),
    ];

    public static IServiceCollection AddPlatformBillingProvider(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var section = configuration.GetSection(PlatformBillingOptions.SectionName);
        services.Configure<PlatformBillingOptions>(section);

        // #3211 — the sandbox-gating policy (default false → prod-safe). The POLICY is the platform's, but
        // its only consumer is the selected acquirer's callback translator (#5041), so it is registered
        // with the acquirer rather than beside the reconcile handler that no longer reads it.
        services.AddSingleton(sp => new BillingReconcileOptions(
            sp.GetRequiredService<IOptions<PlatformBillingOptions>>().Value.AllowSandboxSuccess));

        var configured = section[nameof(PlatformBillingOptions.Provider)];
        var selected = string.IsNullOrWhiteSpace(configured)
            ? PlatformBillingProviders.LiqPay
            : configured.Trim();

        foreach (var (name, register) in Acquirers)
        {
            if (!string.Equals(name, selected, StringComparison.OrdinalIgnoreCase))
                continue;

            // Write the acquirer that was actually registered back into the bound options, canonically
            // cased. Without this the effective default lives only in this method: a stand that configures
            // nothing binds Provider = "" and anything asking the options which acquirer is active — a
            // health surface, a diagnostic — reads "unconfigured" on a stand that is configured.
            services.PostConfigure<PlatformBillingOptions>(o => o.Provider = name);
            register(services);
            return services;
        }

        // A name nobody registered must not resolve to the default. Falling back would bill through
        // LiqPay on a stand whose operator believes — and whose runbook says — it is billing through
        // someone else, and the only symptom would be money arriving in the wrong merchant account.
        throw new InvalidOperationException("platform.billing.provider_not_supported");
    }

    private static void AddLiqPay(IServiceCollection services)
    {
        // Stateless (only IOptions), hence singletons — #3180c for the signer, #3180d for the verifier.
        services.AddSingleton<IBillingProvider, LiqPayBillingProvider>();
        services.AddSingleton<IBillingSignatureVerifier, LiqPayBillingSignatureVerifier>();

        // #5041 — the callback translator: LiqPay's field names and status words, so the reconcile core
        // works on a provider-agnostic result. Stateless apart from the sandbox-gating policy record.
        services.AddSingleton<IBillingCallbackTranslator, LiqPayBillingCallbackTranslator>();

        // #3180f — the outbound server-side charge: a typed HttpClient pointed at the configured LiqPay
        // server-API root, overridable so a non-prod stand can point elsewhere.
        services.AddHttpClient<IBillingHttpTransport, LiqPayBillingHttpTransport>((sp, client) =>
        {
            var o = sp.GetRequiredService<IOptions<PlatformBillingOptions>>().Value;
            var baseUrl = string.IsNullOrWhiteSpace(o.ApiBaseUrl) ? "https://www.liqpay.ua/" : o.ApiBaseUrl;
            client.BaseAddress = new Uri(baseUrl);
            client.Timeout = TimeSpan.FromSeconds(30);
        });
    }

    // #5162 — the acquirer the owner ruled on 2026-09-05 that platform billing runs through. The same four
    // seams as LiqPay, and registered by the same all-or-nothing rule; what differs is that three of the
    // four need HTTP of their own, because this acquirer mints its checkout page and publishes its
    // verification key rather than answering both from a shared secret.
    private static void AddMonobank(IServiceCollection services)
    {
        // The hosted capture is a live API call on this acquirer (it mints one invoice page per purchase),
        // so the provider itself is a typed HttpClient — not a stateless singleton like LiqPay's signer.
        services.AddHttpClient<IBillingProvider, MonobankBillingProvider>(ConfigureMonobankClient);

        // The callback verification key is the ACQUIRER'S, fetched over HTTP and cached across callbacks —
        // so this one holds state and must be a SINGLETON. Not AddHttpClient<TInterface, TImpl>, which
        // registers the implementation TRANSIENT: every callback would then get its own empty cache, fetch
        // the key again, and the rotation-refetch rule would never fire because nothing was ever old.
        services.AddHttpClient(MonobankBillingPublicKeyCache.HttpClientName, ConfigureMonobankClient);
        services.AddSingleton<IMonobankBillingPublicKeyCache>(sp => new MonobankBillingPublicKeyCache(
            sp.GetRequiredService<IHttpClientFactory>(),
            // TimeProvider is not registered in every host that composes this module (the selection is
            // testable on its own — that is why it is its own extension), and the cache only needs it to
            // age an entry. Falling back to the system clock keeps the registration self-sufficient.
            sp.GetService<TimeProvider>() ?? TimeProvider.System,
            sp.GetRequiredService<IOptions<PlatformBillingOptions>>()));
        services.AddSingleton<IBillingSignatureVerifier>(sp => new MonobankBillingSignatureVerifier(
            sp.GetRequiredService<IMonobankBillingPublicKeyCache>(),
            sp.GetRequiredService<ILogger<MonobankBillingSignatureVerifier>>()));

        // #5041 — the callback translator: Monobank's field names and status words. Stateless; it does not
        // read the sandbox-gating policy because this acquirer has no sandbox status word to gate.
        services.AddSingleton<IBillingCallbackTranslator, MonobankBillingCallbackTranslator>();

        // #3180f — the outbound server-side renewal charge.
        services.AddHttpClient<IBillingHttpTransport, MonobankBillingHttpTransport>(ConfigureMonobankClient);
    }

    private static void ConfigureMonobankClient(IServiceProvider sp, HttpClient client)
    {
        var o = sp.GetRequiredService<IOptions<PlatformBillingOptions>>().Value;
        var baseUrl = string.IsNullOrWhiteSpace(o.MonobankApiBaseUrl) ? "https://api.monobank.ua/" : o.MonobankApiBaseUrl;
        client.BaseAddress = new Uri(baseUrl);
        client.Timeout = TimeSpan.FromSeconds(30);
    }
}
