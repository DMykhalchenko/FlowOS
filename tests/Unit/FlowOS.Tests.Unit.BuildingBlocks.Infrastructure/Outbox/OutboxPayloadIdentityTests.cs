// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using Xunit;

namespace FlowOS.Tests.Unit.BuildingBlocks.Infrastructure.Outbox;

// #5987 — the only thing ever read out of a stuck message's Payload for display.
public sealed class OutboxPayloadIdentityTests
{
    [Fact]
    public void ATopLevelGuidString_IsExtracted()
    {
        var id = Guid.NewGuid();
        var json = $$"""{"BookingId":"{{id}}","Reason":"cancelled"}""";

        Assert.Equal(id, OutboxPayloadIdentity.TryExtractSubjectId(json));
    }

    [Fact]
    public void AValueWrapperObjectShape_IsExtracted()
    {
        var id = Guid.NewGuid();
        var json = $$"""{"SubscriptionId":{"Value":"{{id}}"},"Reason":"failed"}""";

        Assert.Equal(id, OutboxPayloadIdentity.TryExtractSubjectId(json));
    }

    [Fact]
    public void ANonGuidString_IsNeverACandidate()
    {
        var json = """{"Name":"danylo@example.com","Reason":"cancelled"}""";

        Assert.Null(OutboxPayloadIdentity.TryExtractSubjectId(json));
    }

    [Fact]
    public void ANestedPropertyMoreThanOneLevelDeep_IsNeverACandidate()
    {
        var id = Guid.NewGuid();
        var json = "{\"Envelope\":{\"Inner\":{\"Value\":\"" + id + "\"}}}";

        Assert.Null(OutboxPayloadIdentity.TryExtractSubjectId(json));
    }

    [Fact]
    public void NoCandidateProperty_ReturnsNull()
    {
        var json = """{"Amount":100,"Currency":"UAH"}""";

        Assert.Null(OutboxPayloadIdentity.TryExtractSubjectId(json));
    }

    [Fact]
    public void TenantId_IsSkippedEvenWhenGuidShaped()
    {
        var tenantId = Guid.NewGuid();
        var subjectId = Guid.NewGuid();
        var json = $$"""{"TenantId":"{{tenantId}}","BookingId":"{{subjectId}}"}""";

        Assert.Equal(subjectId, OutboxPayloadIdentity.TryExtractSubjectId(json));
    }

    [Fact]
    public void TenantIdOnly_ReturnsNull()
    {
        var json = $$"""{"TenantId":"{{Guid.NewGuid()}}"}""";

        Assert.Null(OutboxPayloadIdentity.TryExtractSubjectId(json));
    }

    [Fact]
    public void UnparsablePayload_ReturnsNullRatherThanThrowing()
    {
        Assert.Null(OutboxPayloadIdentity.TryExtractSubjectId("not json"));
    }
}
