namespace FlowOS.Modules.Platform.Domain.Identity;

public static class FlowOSRoles
{
    public const string PlatformOwner = "PlatformOwner";
    public const string PlatformAdmin = "PlatformAdmin";
    public const string BillingAdmin = "BillingAdmin";
    public const string SupportAdmin = "SupportAdmin";

    public const string StudioOwner = "StudioOwner";
    public const string StudioAdmin = "StudioAdmin";
    public const string Instructor = "Instructor";
    public const string Receptionist = "Receptionist";
    public const string Client = "Client";

    public static readonly IReadOnlyList<string> PlatformRoles =
        [PlatformOwner, PlatformAdmin, BillingAdmin, SupportAdmin];

    public static readonly IReadOnlyList<string> StudioRoles =
        [StudioOwner, StudioAdmin, Instructor, Receptionist, Client];
}
