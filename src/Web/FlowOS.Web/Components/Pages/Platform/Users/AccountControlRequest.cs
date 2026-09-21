// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Identity;

namespace FlowOS.Web.Components.Pages.Platform.Users;

// What the sheet hands the page: which control, why (Lock only), and the operator's words.
public sealed record AccountControlRequest(AccountControlAction Action, AccountLockKind? Kind, string Reason);
