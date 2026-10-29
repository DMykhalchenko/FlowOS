// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Attendance.Domain;

// #8664 — the reflection window is one rule held by the aggregate. IsReflectionWindowOpen is what the
// aggregate's own guards ask; ReflectionWindowOpenAt is the same rule as a predicate a repository can hand
// to SQL. They are two spellings of one instant, so they are pinned to each other at the edges of the window
// rather than trusted to agree.
public sealed class ReflectionWindowRuleTests
{
    private static readonly DateTimeOffset ClassEnd = new(2026, 7, 20, 19, 0, 0, TimeSpan.Zero);

    private static TrustSubjectRef ASubject() => TrustSubjectRef.From(PlatformActorId.New());

    private static ActOccurrence AnOpenClass() => ActOccurrence.Open(TenantId.New(), SlotId.New(), ASubject(), ClassEnd);

    private static ActOccurrence ASealedClass()
    {
        var occurrence = AnOpenClass();
        occurrence.SealOnTimeout(new AlwaysAssembled());
        return occurrence;
    }

    private static ActOccurrence AnAbandonedClass()
    {
        var occurrence = AnOpenClass();
        occurrence.Abandon("slot_cancelled", ClassEnd);
        return occurrence;
    }

    private static void AssertTheTwoSpellingsAgree(ActOccurrence occurrence, DateTimeOffset now, bool expectedOpen)
    {
        Assert.Equal(expectedOpen, occurrence.IsReflectionWindowOpen(now));
        Assert.Equal(expectedOpen, ActOccurrence.ReflectionWindowOpenAt(now).Compile()(occurrence));
    }

    [Fact]
    public void TheWindowIsOpenFromTheEndOfTheClass_ThroughExactlyFortyEightHoursAfterIt()
    {
        foreach (var occurrence in new[] { AnOpenClass(), ASealedClass() })
        {
            AssertTheTwoSpellingsAgree(occurrence, ClassEnd, expectedOpen: true);
            AssertTheTwoSpellingsAgree(occurrence, ClassEnd + ActOccurrence.ReflectionWindow, expectedOpen: true);
        }
    }

    [Fact]
    public void TheWindowIsClosedOneTickAfterFortyEightHours()
    {
        var justAfter = ClassEnd + ActOccurrence.ReflectionWindow + TimeSpan.FromTicks(1);

        foreach (var occurrence in new[] { AnOpenClass(), ASealedClass() })
            AssertTheTwoSpellingsAgree(occurrence, justAfter, expectedOpen: false);
    }

    [Fact]
    public void TheWindowIsAnchoredOnTheEndOfTheClass_NeverOnTheSeal()
    {
        // SealOnTimeout stamps the real seal instant, which is nowhere near this fixed class end; a window
        // anchored on the seal would put its edge decades away from ClassEnd + 48 h.
        var sealedClass = ASealedClass();
        Assert.NotNull(sealedClass.SealedAt);

        AssertTheTwoSpellingsAgree(sealedClass, ClassEnd + ActOccurrence.ReflectionWindow - TimeSpan.FromTicks(1), expectedOpen: true);
        AssertTheTwoSpellingsAgree(sealedClass, ClassEnd + ActOccurrence.ReflectionWindow + TimeSpan.FromTicks(1), expectedOpen: false);
    }

    [Fact]
    public void AnAbandonedClassHasNoWindow_WhateverTheInstant()
    {
        var abandoned = AnAbandonedClass();

        AssertTheTwoSpellingsAgree(abandoned, ClassEnd, expectedOpen: false);
        AssertTheTwoSpellingsAgree(abandoned, ClassEnd + TimeSpan.FromHours(1), expectedOpen: false);
    }

    private sealed class AlwaysAssembled : IPresenceProof
    {
        public PresenceProofResult TryAssemble(ActOccurrence occurrence) => new PresenceProofResult.Assembled();
    }
}
