// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.LearningPaths;

// One step a preset seeds — a title RESOURCE KEY (never literal copy, per
// docs/architecture/localization.md) plus the IsRequired flag AddStepCommand needs. Never
// "Template" — LearningPath itself already owns that concept
// (docs/architecture/domain/content-hub-blueprint.md §B2).
public sealed record LearningPathPresetStep(string TitleKey, bool IsRequired);

public sealed record LearningPathPreset(string TitleKey, IReadOnlyList<LearningPathPresetStep> Steps);

// The Кроки-empty starter picker's data (component-canon.md §4a, docs/ui/pages/admin/learning-paths/spec.md,
// #6128/#6118). Static and non-persisted by design — no aggregate, no domain event; a selection simply
// issues the same CreateLearningPathCommand + AddStepCommand calls an ordinary manual create would.
public static class LearningPathPresets
{
    public static IReadOnlyList<LearningPathPreset> All { get; } =
    [
        new("LearningPathEditor.Preset.Welcome.Title",
        [
            new("LearningPathEditor.Preset.Welcome.Step1", true),
            new("LearningPathEditor.Preset.Welcome.Step2", true),
            new("LearningPathEditor.Preset.Welcome.Step3", true),
        ]),
        new("LearningPathEditor.Preset.SkillProgress.Title",
        [
            new("LearningPathEditor.Preset.SkillProgress.Step1", true),
            new("LearningPathEditor.Preset.SkillProgress.Step2", true),
            new("LearningPathEditor.Preset.SkillProgress.Step3", true),
        ]),
        new("LearningPathEditor.Preset.OnboardingAssessment.Title",
        [
            new("LearningPathEditor.Preset.OnboardingAssessment.Step1", true),
            new("LearningPathEditor.Preset.OnboardingAssessment.Step2", true),
            new("LearningPathEditor.Preset.OnboardingAssessment.Step3", true),
            new("LearningPathEditor.Preset.OnboardingAssessment.Step4", false),
        ]),
        new("LearningPathEditor.Preset.SingleModule.Title",
        [
            new("LearningPathEditor.Preset.SingleModule.Step1", true),
        ]),
    ];
}
