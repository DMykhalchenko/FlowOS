// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Seeding;

// FlowOS#11048 — what the stand may reset. A reset archives accounts, so it is confined to accounts a seed scenario made: those on a stand domain. The list is its own (the sign-in door of the
// stand has a shorter one, VerificationStandSession): a leaked secret reaches seed data and nothing else, and a state that owns a real-looking account is not resettable at all.
internal static class StandScope
{
    private static readonly string[] Domains = ["@vstand.flowos.ua", "@demo.flowos.ua", "@mockups.flowos.ua"];

    public static bool IsStandAccount(string email) => Domains.Any(d => email.EndsWith(d, StringComparison.OrdinalIgnoreCase));

    public static bool IsStandDomain(string domain) => IsStandAccount("x@" + domain);

    public static bool IsResettable(StandState state) =>
        state.HasData && state.Accounts.All(IsStandAccount) && state.AccountDomains.All(IsStandDomain);
}
