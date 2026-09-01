using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.Platform.Domain.Subscriptions;

namespace FlowOS.Tests.Architecture.Platform;

// #4890 — Platform records which legal instrument a buyer accepted using its OWN enum, because it does not
// reference ContentHub and must not. The Web-layer resolver (AcceptedTermsResolver) bridges the two, and
// both enums are persisted BY NAME — so a rename on either side silently orphans stored acceptance rows
// while every build stays green. That is the failure this guard exists to make loud.
//
// It deliberately does NOT require the two sets to be equal: ContentHub publishes instruments a purchase
// does not conclude (PrivacyPolicy, TermsOfService). The invariant is one-directional — every kind Platform
// can record must exist in ContentHub under the same name.
public sealed class AcceptedLegalDocumentKindParityGuardTests
{
    [Fact]
    public void EveryAcceptedKind_HasASameNamedLegalDocumentKind()
    {
        var published = Enum.GetNames<LegalDocumentKind>();
        var accepted = Enum.GetNames<AcceptedLegalDocumentKind>();

        // The control: a guard over an empty set passes for the wrong reason. Both enums must be non-empty
        // and the accepted set must actually be a strict subset, or this test proves nothing.
        // The control, phrased as the invariant and not as today's counts: a later change that makes a
        // purchase also record TermsOfService would make the two sets equal in size, and a strict `<` here
        // would then fail for a change that keeps the invariant perfectly — sending the next author to
        // edit the guard instead of the code.
        Assert.NotEmpty(accepted);
        Assert.True(accepted.Length <= published.Length, "A purchase cannot accept more kinds than exist.");

        var orphaned = accepted.Except(published).ToArray();
        Assert.True(
            orphaned.Length == 0,
            $"AcceptedLegalDocumentKind has no LegalDocumentKind of the same name: {string.Join(", ", orphaned)}. "
            + "Both are persisted by name — renaming either side orphans every stored acceptance.");
    }
}
