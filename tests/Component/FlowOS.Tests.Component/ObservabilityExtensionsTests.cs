// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Observability;
using Xunit;

namespace FlowOS.Tests.Component;

// #5394 — the SelfLog writer is the diagnostic channel for exactly the outage where a sink keeps
// failing on every flush of a periodic-batching sink, so it must not itself flood or throw during
// that outage — the two properties this covers.
public sealed class ObservabilityExtensionsTests
{
    [Fact]
    public void BuildSelfLogWriter_DropsConsecutiveDuplicateMessages()
    {
        var written = new List<string>();
        var writer = ObservabilityExtensions.BuildSelfLogWriter(written.Add);

        writer("sink failed: endpoint unreachable");
        writer("sink failed: endpoint unreachable");
        writer("sink failed: endpoint unreachable");

        Assert.Equal(["sink failed: endpoint unreachable"], written);
    }

    [Fact]
    public void BuildSelfLogWriter_WritesAgainOnceTheMessageChanges()
    {
        var written = new List<string>();
        var writer = ObservabilityExtensions.BuildSelfLogWriter(written.Add);

        writer("sink failed: endpoint unreachable");
        writer("sink failed: endpoint unreachable");
        writer("sink recovered");

        Assert.Equal(["sink failed: endpoint unreachable", "sink recovered"], written);
    }

    [Fact]
    public void BuildSelfLogWriter_SwallowsAnExceptionFromTheUnderlyingWrite()
    {
        var writer = ObservabilityExtensions.BuildSelfLogWriter(_ => throw new InvalidOperationException("stderr is broken"));

        var exception = Record.Exception(() => writer("sink failed"));

        Assert.Null(exception);
    }
}
