// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Subscriptions;

/// <summary>
/// Who is actually executing a signature, as distinct from who pays (#4507). A ФОП signs for themselves;
/// a ТОВ needs its director or an authorised representative — so this is captured at signing time, never
/// inferred from the account holder.
/// </summary>
public enum SignerRole
{
    AccountHolder,
    AuthorizedRepresentative,
}
