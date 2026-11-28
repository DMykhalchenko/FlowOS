// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Security;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace FlowOS.Tests.Component;

/// <summary>#11604 — which opening of a bearer link is counted against the brake, and against which address.</summary>
public sealed class LinkVerdictTests
{
    private const string CircuitAddress = "203.0.113.7";

    private readonly List<string> _counted = [];

    private bool Admit(string address)
    {
        _counted.Add(address);
        return true;
    }

    [Fact]
    public void TheCircuitStart_KeepsTheVerdictOfTheSameLink_AndCountsNothing()
    {
        var kept = new LinkVerdict("a", Refused: true);

        var verdict = LinkVerdict.Judge(kept, "a", http: null, CircuitAddress, Admit);

        Assert.True(verdict.Refused);
        Assert.Empty(_counted);
    }

    [Fact]
    public void AVerdictKeptForAnotherLink_DoesNotCoverThisOne()
    {
        var verdict = LinkVerdict.Judge(new LinkVerdict("a", Refused: false), "b", http: null, CircuitAddress, _ => false);

        Assert.Equal(new LinkVerdict("b", Refused: true), verdict);
    }

    [Fact]
    public void ARequest_IsCountedAgainstItsOwnAddress_WhateverWasKept()
    {
        var http = new DefaultHttpContext();
        http.Request.Headers["CF-Connecting-IP"] = "198.51.100.4";

        var verdict = LinkVerdict.Judge(new LinkVerdict("a", Refused: true), "a", http, CircuitAddress, Admit);

        Assert.False(verdict.Refused);
        Assert.Equal(["198.51.100.4"], _counted);
    }

    [Fact]
    public void ACircuitWithNoAddress_IsCountedTogetherWithTheOtherUnknownOnes()
    {
        LinkVerdict.Judge(kept: null, "a", http: null, circuitIp: null, Admit);

        Assert.Equal(["unknown"], _counted);
    }
}
