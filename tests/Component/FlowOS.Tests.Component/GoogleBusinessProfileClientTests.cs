// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Text;
using FlowOS.Modules.Integrations.Application.GoogleBusinessProfile;
using FlowOS.Modules.Integrations.Infrastructure.GoogleBusinessProfile;
using Xunit;

namespace FlowOS.Tests.Component;

// #10258 (G4) — the Business Profile REST shapes. NOT verified against the live API (its quota is zero until Google approves the access
// request): these pin that the client follows the documented shapes (accounts → locations with a read mask → placeActionLinks) and that a
// refusal keeps its status, so an expired token can be told from the rest.
public sealed class GoogleBusinessProfileClientTests
{
    [Fact]
    public async Task GetFirstLocation_ReadsTheFirstAccountThenItsFirstLocation_WithTheBearerToken()
    {
        var handler = new ScriptedHandler(
            (HttpStatusCode.OK, """{"accounts":[{"name":"accounts/42"}]}"""),
            (HttpStatusCode.OK, """{"locations":[{"name":"locations/7","title":"Простір Дихання","storefrontAddress":{"locality":"Київ","addressLines":["вул. Петра Сагайдачного, 12","2 поверх"]},"phoneNumbers":{"primaryPhone":"+380 67 123 45 67"}}]}"""));
        var client = new GoogleBusinessProfileClient(new HttpClient(handler));

        var location = await client.GetFirstLocationAsync("tok", CancellationToken.None);

        Assert.Equal(new GoogleBusinessLocation("locations/7", "Простір Дихання", "вул. Петра Сагайдачного, 12, 2 поверх", "Київ", "+380 67 123 45 67"), location);
        Assert.All(handler.Requests, r => Assert.Equal("Bearer tok", r.Authorization));
        Assert.Equal("https://mybusinessaccountmanagement.googleapis.com/v1/accounts", handler.Requests[0].Url);
        Assert.StartsWith("https://mybusinessbusinessinformation.googleapis.com/v1/accounts/42/locations?readMask=", handler.Requests[1].Url, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetFirstLocation_WithNoAccountOrNoLocation_IsNull()
    {
        var noAccounts = new GoogleBusinessProfileClient(new HttpClient(new ScriptedHandler((HttpStatusCode.OK, "{}"))));
        Assert.Null(await noAccounts.GetFirstLocationAsync("tok", CancellationToken.None));

        var noLocations = new GoogleBusinessProfileClient(new HttpClient(new ScriptedHandler(
            (HttpStatusCode.OK, """{"accounts":[{"name":"accounts/42"}]}"""),
            (HttpStatusCode.OK, "{}"))));
        Assert.Null(await noLocations.GetFirstLocationAsync("tok", CancellationToken.None));
    }

    [Fact]
    public async Task SetBookingLink_PostsAnAppointmentLinkToThePlaceActionsOfTheLocation()
    {
        var handler = new ScriptedHandler((HttpStatusCode.OK, "{}"));
        var client = new GoogleBusinessProfileClient(new HttpClient(handler));

        await client.SetBookingLinkAsync("tok", "locations/7", new Uri("https://flowos.in.ua/s/prostir-dykhannia"), CancellationToken.None);

        var request = Assert.Single(handler.Requests);
        Assert.Equal("POST", request.Method);
        Assert.Equal("https://mybusinessplaceactions.googleapis.com/v1/locations/7/placeActionLinks", request.Url);
        Assert.Contains("\"placeActionType\":\"APPOINTMENT\"", request.Body, StringComparison.Ordinal);
        Assert.Contains("\"uri\":\"https://flowos.in.ua/s/prostir-dykhannia\"", request.Body, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, true)]
    [InlineData(HttpStatusCode.TooManyRequests, false)]
    [InlineData(HttpStatusCode.Forbidden, false)]
    public async Task ARefusal_KeepsItsStatus_AndOnlyA401IsRecoverableByRefresh(HttpStatusCode status, bool unauthorized)
    {
        var client = new GoogleBusinessProfileClient(new HttpClient(new ScriptedHandler((status, """{"error":"quota"}"""))));

        var ex = await Assert.ThrowsAsync<GoogleBusinessApiException>(() => client.GetFirstLocationAsync("tok", CancellationToken.None));

        Assert.Equal((int)status, ex.StatusCode);
        Assert.Equal(unauthorized, ex.IsUnauthorized);
    }

    private sealed record Seen(string Method, string Url, string? Authorization, string Body);

    private sealed class ScriptedHandler : HttpMessageHandler
    {
        private readonly Queue<(HttpStatusCode Status, string Body)> _responses;

        public ScriptedHandler(params (HttpStatusCode Status, string Body)[] responses) => _responses = new Queue<(HttpStatusCode, string)>(responses);

        public List<Seen> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Add(new Seen(request.Method.Method, request.RequestUri!.ToString(), request.Headers.Authorization?.ToString(), body));
            var (status, payload) = _responses.Dequeue();
            return new HttpResponseMessage(status) { Content = new StringContent(payload, Encoding.UTF8, "application/json") };
        }
    }
}
