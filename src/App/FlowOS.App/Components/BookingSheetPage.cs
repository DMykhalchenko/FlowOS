// SPDX-License-Identifier: Apache-2.0
using FlowOS.App.PlatformServices;
using FlowOS.ClientHttp;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;

namespace FlowOS.App.Components;

// A page of the site with a class open over it (`?event=`): the rest of the address stays, and the list under a closed sheet is the one it was opened from (#13973, #13988, #13990).
public abstract class BookingSheetPage : SheetPage
{
    [Inject] protected ShellBrowser Browser { get; set; } = default!;
    [Inject] private FirstPartyHttpOptions Host { get; set; } = default!;

    [SupplyParameterFromQuery(Name = "event")] protected Guid? Event { get; set; }

    protected override string Address => "/" + Navigation.ToBaseRelativePath(Navigation.GetUriWithQueryParameter("event", (Guid?)null));

    protected override bool SheetOpen => Event is not null;

    /// <summary>The site the pictures of the page are read from.</summary>
    protected string MediaHost => Host.BaseAddress.GetLeftPart(UriPartial.Authority);

    protected BookedClass? Sheet { get; set; }

    /// <summary>Counts the returns from the web, so the class that is not booked is read anew.</summary>
    protected int Returns { get; private set; }

    /// <summary>The list counts the places of its classes anew.</summary>
    protected abstract Task ReloadListAsync();

    protected override async Task OnInitializedAsync()
    {
        Browser.CameBack += ReadAgain;
        await base.OnInitializedAsync();
    }

    protected async Task CloseAndReloadAsync()
    {
        await CloseAsync();
        await ReloadListAsync();
    }

    // The same sheet becomes the booked class, and the list behind it is read again.
    protected async Task ShowBookingAsync(bool owed)
    {
        if (Sheet is { } sheet)
            await sheet.ReloadAsync(awaitDebt: owed);
        await ReloadListAsync();
    }

    // The booking is of another class now, which takes the place of this one in the history.
    protected async Task ShowMovedAsync(Guid slot)
    {
        if (slot != Event)
            Navigation.NavigateTo(Navigation.GetUriWithQueryParameter("event", slot), replace: true);
        await ReloadListAsync();
    }

    // Another date of the series takes the place of this class in the history, so closing it leads to the list.
    protected void ShowDate(Guid slot) => Navigation.NavigateTo(Navigation.GetUriWithQueryParameter("event", slot), replace: true);

    // A class was paid or booked on the web, or nothing at all: only the server knows.
    private void ReadAgain() => _ = InvokeAsync(async () =>
    {
        await ShowBookingAsync(owed: false);
        Returns++;
        StateHasChanged();
    });

    protected override void Leave() => Browser.CameBack -= ReadAgain;
}
