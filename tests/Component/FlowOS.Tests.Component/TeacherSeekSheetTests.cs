// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Relationships;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #12156 layer 5b (board ChatSeekResponse): «Відгукнутися» records the answer and opens the conversation with the space that asked, with the profile card and the first line prepared; «Не цікаво» only puts the row away.
public sealed class TeacherSeekSheetTests : FlowOSTestContext
{
    private static readonly PlatformActorId Teacher = PlatformActorId.New();
    private static readonly Guid RequestId = Guid.NewGuid();
    private static readonly Guid SpaceId = Guid.NewGuid();

    private readonly ITeacherSeekInboxClient _client = Substitute.For<ITeacherSeekInboxClient>();

    private ShellDockState Dock => Services.GetRequiredService<ShellDockState>();

    private IRenderedComponent<TeacherSeekSheet> Render()
    {
        _client.GetAsync(Teacher, RequestId, Arg.Any<CancellationToken>()).Returns(new TeacherSeekOfferDto(
            RequestId, "Простір Дихання", "Київ", "Звукотерапія", SessionFormat.Group,
            new SeekWhen(SeekDays.Tuesday, PartsOfDay.Evening, null), TeacherSeekArrangement.InSchedule, null));
        Services.AddSingleton(_client);
        var cut = Render<TeacherSeekSheet>(p => p.Add(x => x.Actor, Teacher).Add(x => x.RequestId, RequestId));
        cut.WaitForAssertion(() => Assert.Equal(2, Dock.Current!.Keys!.Count));
        return cut;
    }

    [Fact]
    public async Task Respond_RecordsTheAnswer_AndOpensTheConversationWithTheSpace_WithTheProfileCardAndTheDiscipline()
    {
        _client.RespondAsync(Teacher, RequestId, Arg.Any<CancellationToken>()).Returns(new TeacherSeekAnswerDto(SpaceId, "Звукотерапія"));
        var cut = Render();

        await cut.InvokeAsync(() => Dock.Current!.Keys![0].OnClick.InvokeAsync());

        await _client.Received(1).RespondAsync(Teacher, RequestId, Arg.Any<CancellationToken>());
        Assert.EndsWith($"/me/messages/c/new?space={SpaceId}&card=teacher&d={Uri.EscapeDataString("Звукотерапія")}", Services.GetRequiredService<NavigationManager>().Uri);
    }

    [Fact]
    public async Task Dismiss_RecordsOnlyTheNo_AndOpensNoConversation()
    {
        var cut = Render();
        var before = Services.GetRequiredService<NavigationManager>().Uri;

        await cut.InvokeAsync(() => Dock.Current!.Keys![1].OnClick.InvokeAsync());

        await _client.Received(1).DismissAsync(Teacher, RequestId, Arg.Any<CancellationToken>());
        await _client.DidNotReceive().RespondAsync(Teacher, RequestId, Arg.Any<CancellationToken>());
        Assert.Equal(before, Services.GetRequiredService<NavigationManager>().Uri);
    }
}
