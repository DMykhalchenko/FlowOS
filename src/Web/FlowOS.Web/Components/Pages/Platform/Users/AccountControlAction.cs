// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components.Pages.Platform.Users;

// The five operator account controls (DEC-141). Never persisted — a page-local discriminator, so the order
// carries no meaning.
public enum AccountControlAction
{
    Lock,
    Unlock,
    SessionsEnd,
    MarkInternal,
    ClearInternal
}
