using FlowOS.Tests.TestKit;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

// #2986 — every scenario class in THIS assembly shares one world, and therefore one Postgres container.
//
// The progression is worth keeping, because each step was found by a failure rather than by design.
// The first version stood a container up per [Fact] — fifteen of them — which starved the machine and
// made unrelated bUnit tests time out in a different project, a defect invisible from the diff that
// caused it. Per-CLASS sharing cut that to four; main then went red with the same signature while the
// same code passed on a quieter node.
//
// The container was never what isolated scenarios — the TENANT is, exactly as in production, where one
// database serves every studio (ADR-0002). So nothing is lost by sharing and a great deal of load is.
//
// xUnit discovers a collection definition only in the assembly that DECLARES it, which is why this file
// exists once per test assembly rather than once in the shared kit. That was found by running it: a
// definition in the kit compiled fine and left every scenario with "constructor parameters did not have
// matching fixture data".
// This file is linked into several assemblies, and one of them may hold no scenario class of its own.
#pragma warning disable xUnit1073
[CollectionDefinition(Name)]
public sealed class ScenarioCollection : ICollectionFixture<ScenarioWorld>
{
    public const string Name = "scenario-world";
}
#pragma warning restore xUnit1073
