// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Relationships;

/// <summary>What the «Шукаю» form shows of the space or the teacher whose link it is (boards SeekForm, SeekFormTeacher): the head and the chips of «Що». No id of either is in it.</summary>
public sealed record SeekFormView(SeekTargetKind Kind, string Slug, string Name, string? AreaLine, string? LogoRef, IReadOnlyList<SeekDisciplineChip> Disciplines);
