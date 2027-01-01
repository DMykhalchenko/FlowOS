// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Memberships;

/// <summary>The host-only registrations of the Memberships area, moved out of Program.cs (#11377, docs/architecture/web-composition-root.md).</summary>
public static class MembershipsWebExtensions
{
    public static IServiceCollection AddMembershipsWeb(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<FlowOS.Web.Memberships.IStudentMembershipsClient, FlowOS.Web.Memberships.StudentMembershipsClient>();

        services.AddScoped<FlowOS.Web.Memberships.TeacherAbonementForBooking>();

        services.AddScoped<FlowOS.Web.Memberships.ITeacherMembershipPlansClient, FlowOS.Web.Memberships.TeacherMembershipPlansClient>();

        services.AddScoped<FlowOS.Web.Memberships.ITeacherGiftClient, FlowOS.Web.Memberships.TeacherGiftClient>();

        services.AddScoped<FlowOS.Web.Memberships.ITeacherGiftOfferClient, FlowOS.Web.Memberships.TeacherGiftOfferClient>();

        services.AddScoped<FlowOS.Web.Memberships.ITeacherGiftSalesClient, FlowOS.Web.Memberships.TeacherGiftSalesClient>();

        services.AddScoped<FlowOS.Web.Memberships.ITeacherMembershipSalesClient, FlowOS.Web.Memberships.TeacherMembershipSalesClient>();

        return services;
    }
}
