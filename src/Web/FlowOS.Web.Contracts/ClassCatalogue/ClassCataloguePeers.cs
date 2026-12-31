// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.ClassCatalogue;

/// <summary>One teacher of the block «Інші викладачі напряму …»: the profile address, the name and the disciplines the teacher declared.</summary>
public sealed record ClassCataloguePeer(string Slug, string Name, string Disciplines);

/// <summary>The block's words («Інші викладачі напряму «Йога» у Києві») and its 3-4 teachers.</summary>
public sealed record ClassCataloguePeers(string Heading, string Group, IReadOnlyList<ClassCataloguePeer> Teachers);
