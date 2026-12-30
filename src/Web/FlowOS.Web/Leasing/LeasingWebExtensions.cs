// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Leasing;

/// <summary>The host-only registrations of the Leasing area, moved out of Program.cs (#11377, docs/architecture/web-composition-root.md).</summary>
public static class LeasingWebExtensions
{
    public static IServiceCollection AddLeasingWeb(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<FlowOS.Web.Leasing.IPublicHallDemandClient, FlowOS.Web.Leasing.PublicHallDemandClient>();

        services.AddScoped<FlowOS.Web.Leasing.IHallSeekOfferClient, FlowOS.Web.Leasing.HallSeekOfferClient>();

        services.AddScoped<FlowOS.Web.Leasing.IRentChargeClient, FlowOS.Web.Leasing.RentChargeClient>();

        // #13165 — «Оренда за місяць» of the hall owner.
        services.AddScoped<FlowOS.Web.Leasing.IRentMonthClient, FlowOS.Web.Leasing.RentMonthClient>();

        services.AddScoped<FlowOS.Web.Leasing.IHostLeaseClient, FlowOS.Web.Leasing.HostLeaseClient>();

        services.AddScoped<FlowOS.Web.Leasing.IRentalTermsClient, FlowOS.Web.Leasing.RentalTermsClient>();
        services.AddScoped<FlowOS.Web.Leasing.IHallRentClient, FlowOS.Web.Leasing.HallRentClient>();

        // #7342 — Leasing asks which halls a studio holds (to count the rentable ones against its plan); Scheduling answers.
        services.AddScoped<FlowOS.Modules.Leasing.Application.Queries.IStudioHallDirectory, FlowOS.Web.Leasing.StudioHallDirectory>();

        services.AddScoped<FlowOS.Modules.Leasing.Application.Queries.IHallRentalRequesterGate, FlowOS.Web.Leasing.HallRentalRequesterGate>();

        services.AddScoped<FlowOS.Web.Leasing.CancelHallRentalOperation>();

        // #13161 — the teacher's own side of «Скасувати оренду».
        services.AddScoped<FlowOS.Web.Leasing.ITeacherRentalCancelClient, FlowOS.Web.Leasing.TeacherRentalCancelClient>();

        // #7361 — a teacher's search for a free hall across studios (Web composes Platform + Leasing + Scheduling).
        services.AddScoped<FlowOS.Web.Leasing.FindFreeHallsHandler>();

        services.AddSingleton<FlowOS.Web.Leasing.IFindHallClient, FlowOS.Web.Leasing.FindHallClient>();

        services.AddSingleton<FlowOS.Web.Leasing.IHallSeekMatchCardClient, FlowOS.Web.Leasing.HallSeekMatchCardClient>();

        services.AddSingleton<FlowOS.Web.Leasing.IHallSeekClient, FlowOS.Web.Leasing.HallSeekClient>();

        services.AddSingleton<FlowOS.Web.Leasing.IRentHallClient, FlowOS.Web.Leasing.RentHallClient>();

        services.AddSingleton<FlowOS.Web.Leasing.ISpaceHallsClient, FlowOS.Web.Leasing.SpaceHallsClient>();

        services.AddSingleton<FlowOS.Web.Leasing.ISpaceHallSeekClient, FlowOS.Web.Leasing.SpaceHallSeekClient>();

        services.AddSingleton<FlowOS.Web.Leasing.IHallBusyClient, FlowOS.Web.Leasing.HallBusyClient>();

        // #7337 — Leasing asks whether a hall's window is free of the studio's own classes; Scheduling answers (Web composes both).
        services.AddScoped<FlowOS.Modules.Leasing.Application.Queries.IHallWindowAvailability, FlowOS.Web.Leasing.HallWindowAvailability>();

        services.AddScoped<FlowOS.Web.Leasing.HallSeekMatchService>();

        return services;
    }
}
