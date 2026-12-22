// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Relationships;

/// <summary>One chip of «Що»: the catalogue key the request stores, and the name the viewer reads.</summary>
internal sealed record SeekDisciplineChip(string Key, string Label);
