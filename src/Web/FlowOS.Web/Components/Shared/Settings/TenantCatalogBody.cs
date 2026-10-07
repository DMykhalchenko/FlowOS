// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Components.Shared.Settings;

// The reload-on-Tenant block the catalogue bodies (Rooms, MembershipPlans, Instructors, ContentPages) each carried
// a copy of (#7074, one place since #7112): load once per tenant from OnParametersSet — so a Tenant that arrives or
// changes after the first render is not missed — never re-fetch on a bare re-render with the same Tenant, drop a
// response that a newer load has overtaken, and log a failed load while showing the retry state, not the empty one.
public abstract class TenantCatalogBody : ComponentBase
{
    private TenantId? _loadedFor;
    private bool _loaded;
    private int _loadSeq;
    private ILogger? _log;

    // Null only for a person with no studio — the section is invisible to them (SettingsTree.IsVisible), so the
    // body is never mounted without one; the guard keeps a stray mount from querying with no tenant.
    [Parameter]
    public TenantId? Tenant { get; set; }

    protected bool Loading { get; private set; } = true;

    protected bool Failed { get; private set; }

    [Inject]
    private ILoggerFactory LoggerFactory { get; set; } = default!;

    protected abstract string LoadFailureMessage { get; }

    // Fetches for `tenant` (null when none) and returns what to store; the base runs it only if no newer load has
    // started meanwhile, so a slow response for the old tenant never overwrites the new one.
    protected abstract Task<Action> FetchAsync(TenantId? tenant);

    // The `_loaded` flag is distinct from `_loadedFor == Tenant` so a first render with a null Tenant still loads once.
    protected override async Task OnParametersSetAsync()
    {
        if (_loaded && _loadedFor == Tenant) return;
        _loaded = true;
        _loadedFor = Tenant;
        await LoadAsync();
    }

    protected async Task LoadAsync()
    {
        var seq = ++_loadSeq;
        Loading = true;
        Failed = false;
        try
        {
            var apply = await FetchAsync(Tenant);
            if (seq != _loadSeq) return;
            apply();
        }
        catch (Exception ex)
        {
            (_log ??= LoggerFactory.CreateLogger(GetType())).LogWarning(ex, "{Message}", LoadFailureMessage);
            if (seq != _loadSeq) return;
            Failed = true;
        }
        finally
        {
            if (seq == _loadSeq) Loading = false;
        }
    }
}
