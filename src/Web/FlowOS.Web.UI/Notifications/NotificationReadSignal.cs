// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Notifications;

// #6257 — «some notification was just marked read somewhere on this circuit». Scoped, so in Blazor Server it
// is one instance per circuit, shared by the page that marked and the layout's bell. Without it the bell
// learned about a read done in the feed only on its next 30-second poll, and the cell and the bell — one
// read-state — visibly disagreed in between.
public sealed class NotificationReadSignal
{
    public event Action? Changed;

    public void Raise() => Changed?.Invoke();
}
