// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Application.Platform;

/// <summary>
/// Marks a repository interface (or one of its methods) whose queries SPAN TENANTS — the backoffice's
/// cross-tenant read path (ADR-0022 §3).
/// </summary>
/// <remarks>
/// FlowOS has no EF global tenant filter, so isolation is an explicit <c>TenantId</c> predicate in each
/// repository query, and "bypassing the filter" means writing a query that omits or widens that predicate.
/// Nothing in the compiler or the framework can see that. This attribute is the seam a test CAN see:
/// <c>PlatformAdminReadPathGuardTests</c> fails the build when a type outside an
/// <c>Application/PlatformAdmin/</c> namespace takes a marked interface as a dependency. The rule is then
/// "spanning tenants is only possible from the one place that also owes an audit entry and an operator
/// context", not "remember to".
/// </remarks>
[AttributeUsage(AttributeTargets.Interface | AttributeTargets.Method, AllowMultiple = false, Inherited = false)]
public sealed class CrossTenantReadAttribute : Attribute
{
}
