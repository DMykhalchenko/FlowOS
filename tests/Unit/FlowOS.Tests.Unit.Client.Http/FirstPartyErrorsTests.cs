// SPDX-License-Identifier: Apache-2.0
using System.Net;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.Client.Http;
using Xunit;

namespace FlowOS.Tests.Unit.Client.Http;

public sealed class FirstPartyErrorsTests
{
    [Theory]
    [InlineData("booking_not_open", "tenant.booking_not_open")]
    [InlineData("class_started", "schedule.slot_already_started")]
    public async Task AWordTheServerSendsBecomesTheDomainCodeTheServerImplementationThrows(string word, string expected)
    {
        var error = await FirstPartyErrors.ReadAsync(ScriptedServer.Json(HttpStatusCode.Conflict, $"{{\"error\":\"{word}\"}}"), CancellationToken.None);

        var thrown = Assert.IsType<InvalidOperationException>(error);
        Assert.Equal(expected, thrown.Message);
    }

    [Fact]
    public void TheCodesTheMapNamesAreTheOnesTheDomainDeclares()
    {
        Assert.Equal("tenant.booking_not_open", DomainErrorCodes.Tenant.BookingNotOpen);
        Assert.Equal("schedule.slot_already_started", DomainErrorCodes.Schedule.SlotAlreadyStarted);
    }

    [Theory]
    [InlineData("{\"error\":\"not_found\"}", "not_found")]
    [InlineData("not json", "unknown")]
    [InlineData("[]", "unknown")]
    [InlineData("{\"error\":5}", "unknown")]
    public async Task AWordWithNoCode_KeepsTheStatusAndTheWord(string body, string word)
    {
        var error = await FirstPartyErrors.ReadAsync(ScriptedServer.Json(HttpStatusCode.NotFound, body), CancellationToken.None);

        var thrown = Assert.IsType<FirstPartyApiException>(error);
        Assert.Equal(HttpStatusCode.NotFound, thrown.Status);
        Assert.Equal(word, thrown.Error);
    }
}
