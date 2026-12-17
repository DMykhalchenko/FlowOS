// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Student;

/// <summary>The host-only registrations of the Student area, moved out of Program.cs (#11377, docs/architecture/web-composition-root.md).</summary>
public static class StudentWebExtensions
{
    public static IServiceCollection AddStudentWeb(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<FlowOS.Web.Student.IStudentClient, FlowOS.Web.Student.StudentClient>();

        services.AddScoped<FlowOS.Web.Student.IAccountContactClient, FlowOS.Web.Student.AccountContactClient>();

        services.AddScoped<FlowOS.Web.Student.ITrustReflectionClient, FlowOS.Web.Student.TrustReflectionClient>();

        services.AddScoped<FlowOS.Web.Student.IContactSharingClient, FlowOS.Web.Student.ContactSharingClient>();

        services.AddScoped<FlowOS.Web.Student.IBookingContactClient, FlowOS.Web.Student.BookingContactClient>();

        services.AddScoped<FlowOS.Web.Student.IFollowClient, FlowOS.Web.Student.FollowClient>();

        return services;
    }
}
