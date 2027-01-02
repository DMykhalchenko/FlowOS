// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Infrastructure.Persistence;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Feedback;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Web.Seeding;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

// Every route refuses no token and a token of the wrong kind.
[Trait("Category", "RequiresContainer")]
public sealed class FirstPartyApiRefusalTests(FirstPartyApiEndpointTests.RefusalHost shared)
    : FirstPartyApiEndpointTests, IClassFixture<FirstPartyApiEndpointTests.RefusalHost>
{
    [Theory]
    [MemberData(nameof(Routes))]
    public async Task EveryRoute_RefusesNoTokenAndTheWrongKindOfToken(string method, string path)
    {
        var client = shared.CreateClient();

        var none = await SendAsync(client, method, path, token: null);
        Assert.Equal(HttpStatusCode.Unauthorized, none.StatusCode);
        Assert.Contains("invalid_token", none.Headers.WwwAuthenticate.ToString());

        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(client, method, path, shared.Refresh)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(client, method, path, "fos_ft_not-a-real-token")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(client, method, path, "something-else")).StatusCode);
    }
}
