// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.ClientHttp;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web.FirstParty;
using FlowOS.Web.Settings;
using FlowOS.Web.Student;
using Xunit;

namespace FlowOS.Tests.Unit.Client.Http;

// #13952 — «Безпека» over HTTP.
public sealed class HttpMySecurityClientTests
{
    private static readonly PlatformActorId Me = new(Guid.NewGuid());
    private static readonly ContactSharingDto Sharing = new(true, true, false, PhoneWithSpaces: false, EmailWithSpaces: true, SpacesSwitches: true);

    private static (HttpMySecurityClient Client, ScriptedServer Server) Build(HttpStatusCode status, string body)
    {
        var server = new ScriptedServer(_ => ScriptedServer.Json(status, body));
        return (new HttpMySecurityClient(new HttpClient(server) { BaseAddress = new Uri("https://flowos.in.ua") }), server);
    }

    private static string Sent<T>(T value) => JsonSerializer.Serialize(value, FirstPartyJson.Options);

    [Fact]
    public async Task TheSection_IsReadBackWhole()
    {
        var section = new MySecurity("+380 67 ••• 12 45", true, [new(new DateTimeOffset(2026, 10, 2, 9, 0, 0, TimeSpan.Zero), true)],
            MySignInWayState.Linked, MySignInWayState.NotLinked, MySignInWayState.Unavailable, "olena@example.com", false, false, SignInWay.Telegram, Sharing);
        var (client, server) = Build(HttpStatusCode.OK, Sent(section));

        Assert.Equal(Sent(section), Sent(await client.GetAsync(Me, CancellationToken.None)));
        Assert.Equal((HttpMethod.Get, "/api/me/security"), (server.Seen.Single().Method, server.Seen.Single().Path));
    }

    [Fact]
    public async Task ASwitch_SendsItsChannelAndAudience_AndTakesWhatIsStored()
    {
        var (client, server) = Build(HttpStatusCode.OK, Sent(Sharing));

        Assert.Equal(Sharing, await client.ShareAsync(Me, TeacherContactDisclosureKind.Phone, ContactAudience.Spaces, false, CancellationToken.None));

        var seen = server.Seen.Single();
        Assert.Equal((HttpMethod.Put, "/api/me/security/sharing", """{"channel":"Phone","audience":"Spaces","shared":false}"""), (seen.Method, seen.Path, seen.Body));
    }

    [Fact]
    public async Task ARefusalOfTheDomain_ThrowsItsCode_AndAnyOtherTheServersAnswer()
    {
        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => ShareAsync(HttpStatusCode.Conflict, "student.profile_not_found"));
        Assert.Equal("student.profile_not_found", refused.Message);

        var other = await Assert.ThrowsAsync<FirstPartyApiException>(() => ShareAsync(HttpStatusCode.BadRequest, "invalid_request"));
        Assert.Equal((HttpStatusCode.BadRequest, "invalid_request"), (other.Status, other.Error));

        static Task ShareAsync(HttpStatusCode status, string error) =>
            Build(status, $$"""{"error":"{{error}}"}""").Client.ShareAsync(Me, TeacherContactDisclosureKind.Email, ContactAudience.Teachers, true, CancellationToken.None);
    }
}
