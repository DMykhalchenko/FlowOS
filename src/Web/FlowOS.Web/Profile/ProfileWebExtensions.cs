// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Profile;

/// <summary>The host-only registrations of the Profile area, moved out of Program.cs (#11377, docs/architecture/web-composition-root.md).</summary>
public static class ProfileWebExtensions
{
    public static IServiceCollection AddProfileWeb(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<FlowOS.Web.Profile.IStudentProfileChecklistClient, FlowOS.Web.Profile.StudentProfileChecklistClient>();

        services.AddScoped<FlowOS.Web.Profile.IProfileReminderClient, FlowOS.Web.Profile.ProfileReminderClient>();

        services.AddScoped<FlowOS.Web.Profile.IPersonAvatarClient, FlowOS.Web.Profile.PersonAvatarClient>();

        services.AddScoped<FlowOS.Web.Profile.IProfileHeroClient, FlowOS.Web.Profile.ProfileHeroClient>();

        services.AddScoped<FlowOS.Web.Profile.IPastClassClient, FlowOS.Web.Profile.PastClassClient>();

        return services;
    }
}
