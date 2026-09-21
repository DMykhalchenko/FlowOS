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

    public static readonly IReadOnlyList<string> PlatformRoles =
        [PlatformOwner, PlatformAdmin, PlatformOperator, BillingAdmin, SupportAdmin];

    public static readonly IReadOnlyList<string> FacetRoles =
        [Host, Teacher, Student];
}
