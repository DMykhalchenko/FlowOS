// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Identity;

public static class FlowOSRoles
{
    // Dimension 2 — platform authorization roles (infra rights, no trust).
    public const string PlatformOwner = "PlatformOwner";
    public const string PlatformAdmin = "PlatformAdmin";
    public const string BillingAdmin = "BillingAdmin";
    public const string SupportAdmin = "SupportAdmin";
    public const string PlatformOperator = "PlatformOperator";

    // Dimension 1 — facet identity roles (trust-bearing, no infra rights).
    // Host staff are NOT a facet and NOT a role; they act as agents of the Host.
    public const string Host = "Host";
    public const string Teacher = "Teacher";
    public const string Student = "Student";

    // DEC-319 (#7580): «Юрист» is a RIGHT over any grade, not a grade — privacy requests (DEC-303) and documents (DEC-304). It is held beside one
    // grade (or alone), is not part of PlatformRoleHierarchy's ranking, and is given and taken like a role, with a reason.
    public const string PlatformLegal = "PlatformLegal";

    public static readonly IReadOnlyList<string> PlatformRoles =
        [PlatformOwner, PlatformAdmin, PlatformOperator, BillingAdmin, SupportAdmin, PlatformLegal];

    public static readonly IReadOnlyList<string> FacetRoles =
        [Host, Teacher, Student];
}
