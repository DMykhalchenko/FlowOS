// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;

namespace FlowOS.Modules.DeveloperPlatform.Domain.Misconduct;

// The developer's answer to one report: appended, never changed.
public sealed class AppMisconductResponse : IPlatformOwned
{
    public const int TextMaxLength = 2000;

    public AppMisconductResponseId Id { get; private set; }
    public AppMisconductReportId ReportId { get; private set; }
    public PlatformActorId ActorId { get; private set; }
    public string Text { get; private set; } = string.Empty;
    public DateTimeOffset RespondedAt { get; private set; }

    private AppMisconductResponse() { }

    public static AppMisconductResponse To(
        AppMisconductReport report, AppRegistration app, PlatformActorId actorId, string text, DateTimeOffset now)
    {
        if (report.AppId != app.Id || actorId != app.ActorId)
            throw new InvalidOperationException("developer_platform.app_not_owned");
        var body = text?.Trim() ?? string.Empty;
        if (body.Length is 0 or > TextMaxLength)
            throw new InvalidOperationException("developer_platform.response_invalid");

        return new AppMisconductResponse
        {
            Id = AppMisconductResponseId.New(),
            ReportId = report.Id,
            ActorId = actorId,
            Text = body,
            RespondedAt = now,
        };
    }
}
