// SPDX-License-Identifier: Apache-2.0
using FlowOS.App.Auth;
using FlowOS.App.PlatformServices;
using FlowOS.ClientHttp;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.JSInterop;

namespace FlowOS.App.Components;

// A page of the signed-in person whose address holds the open sheet (#13874), so the phone's «back» closes it.
public abstract class SheetPage : ComponentBase, IDisposable
{
    [Inject] protected NavigationManager Navigation { get; set; } = default!;
    [Inject] private IShellIdentity Identity { get; set; } = default!;
    [Inject] private IJSRuntime JS { get; set; } = default!;
    [Inject] private ShellBack Back { get; set; } = default!;

    [CascadingParameter] private Task<AuthenticationState> Authentication { get; set; } = default!;

    private enum Place { None, Kept, Shown }

    private Place _place;

    protected Guid? Actor { get; private set; }

    /// <summary>The open sheet was opened from this page, so the page is one step back in the history.</summary>
    protected bool OpenedHere { get; set; }

    /// <summary>The address of the page with no sheet open.</summary>
    protected abstract string Address { get; }

    protected abstract bool SheetOpen { get; }

    /// <summary>The open sheet lies over the dock.</summary>
    protected virtual bool SheetCoversDock => true;

    protected override async Task OnInitializedAsync() =>
        Actor = Guid.TryParse((await Authentication).User.FindFirst(ShellSession.ActorClaim)?.Value, out var actor) ? actor : null;

    protected override void OnParametersSet() => TellBack();

    protected void TellBack() => Back.Set(this, SheetOpen ? () => InvokeAsync(CloseAsync) : null, SheetCoversDock);

    protected void OpenSheet(string sheet, Guid id)
    {
        OpenedHere = true;
        _place = Place.Kept;
        _ = TellListAsync("keep");
        Navigation.NavigateTo($"{Address}{(Address.Contains('?') ? '&' : '?')}{sheet}={id}");
    }

    // The list under the sheet stands where the person left it (list-place.js).
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (_place is Place.Kept && SheetOpen)
        {
            _place = Place.Shown;
            await TellListAsync("show");
        }
        else if (_place is Place.Shown && !SheetOpen)
        {
            _place = Place.None;
            await TellListAsync("giveBack");
        }
    }

    private async Task TellListAsync(string what)
    {
        try
        {
            await JS.InvokeVoidAsync("flowosListPlace." + what);
        }
        catch (Exception e) when (e is JSException or JSDisconnectedException)
        {
            // Only the place in the list is lost.
        }
    }

    // A sheet opened from the page is one step of the history, so closing it takes that step back; one opened by a link has no page behind it and is replaced by it.
    protected async Task CloseAsync()
    {
        var stepBack = OpenedHere;
        OpenedHere = false;
        if (stepBack)
        {
            try
            {
                await JS.InvokeVoidAsync("history.back");
                return;
            }
            catch (JSException)
            {
                // The page is still reached by its own address, below.
            }
        }

        Navigation.NavigateTo(Address, replace: true);
    }

    /// <summary>The app showed another page before this one, so «back» has where to go.</summary>
    protected async Task<bool> HasPageBehindAsync()
    {
        try
        {
            return await JS.GetValueAsync<int>("history.length") > 1;
        }
        catch (JSException)
        {
            return false;
        }
    }

    /// <summary>«‹» of a page that is the whole screen is the phone's «back»; one opened by a link from outside gives its place to <paramref name="otherwise"/>.</summary>
    protected async Task LeavePageAsync(string otherwise)
    {
        try
        {
            if (await HasPageBehindAsync())
            {
                await JS.InvokeVoidAsync("history.back");
                return;
            }
        }
        catch (JSException)
        {
            // The other page is still reached by its own address, below.
        }

        Navigation.NavigateTo(otherwise, replace: true);
    }

    // The session was ended elsewhere («Мої пристрої») or its refresh token is spent: the person becomes signed out, and the router takes them to the sign-in.
    protected bool EndWhenSignedOut(Exception e)
    {
        if (e is not FirstPartySignedOutException)
            return false;

        Identity.SignOut();
        return true;
    }

    public void Dispose()
    {
        Back.Set(this, null);
        Leave();
        GC.SuppressFinalize(this);
    }

    /// <summary>The page is going: what it subscribed to is let go.</summary>
    protected virtual void Leave()
    {
    }
}
