// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.LearningPaths.Domain.ValueObjects;

/// <summary>D20-L1 (DEC-246): a plan's progress form with the data that form needs — the ordered level names for Levels, the goal in minutes
/// for Hours, nothing for Steps. Built only through <see cref="Of"/>, so a spec in hand is already valid.</summary>
public sealed record PathFormSpec
{
    public const int MinLevels = 2;
    public const int MaxLevels = 12;
    public const int MaxLevelNameLength = 60;
    public const int MaxHoursGoalMinutes = 60_000;

    public static readonly PathFormSpec Steps = new(PathForm.Steps, [], null);

    public PathForm Form { get; }
    public IReadOnlyList<string> Levels { get; }
    public int? HoursGoalMinutes { get; }

    private PathFormSpec(PathForm form, IReadOnlyList<string> levels, int? hoursGoalMinutes)
    {
        Form = form;
        Levels = levels;
        HoursGoalMinutes = hoursGoalMinutes;
    }

    public static PathFormSpec Levelled(IEnumerable<string> levels) => Of(PathForm.Levels, levels, null);

    public static PathFormSpec Hourly(int goalMinutes) => Of(PathForm.Hours, null, goalMinutes);

    public static PathFormSpec Of(PathForm form, IEnumerable<string>? levels, int? hoursGoalMinutes)
    {
        var names = levels?.Select(l => l?.Trim() ?? string.Empty).ToList() ?? [];

        switch (form)
        {
            case PathForm.Steps:
                if (names.Count > 0 || hoursGoalMinutes is not null)
                    throw new InvalidOperationException("learning_path.form_data_mismatch");
                return Steps;

            case PathForm.Levels:
                if (hoursGoalMinutes is not null)
                    throw new InvalidOperationException("learning_path.form_data_mismatch");
                if (names.Count < MinLevels)
                    throw new InvalidOperationException("learning_path.levels_required");
                if (names.Count > MaxLevels)
                    throw new InvalidOperationException("learning_path.too_many_levels");
                if (names.Any(n => n.Length == 0 || n.Length > MaxLevelNameLength))
                    throw new InvalidOperationException("learning_path.level_name_invalid");
                if (names.Distinct(StringComparer.OrdinalIgnoreCase).Count() != names.Count)
                    throw new InvalidOperationException("learning_path.level_name_duplicate");
                return new PathFormSpec(form, names, null);

            case PathForm.Hours:
                if (names.Count > 0)
                    throw new InvalidOperationException("learning_path.form_data_mismatch");
                if (hoursGoalMinutes is not (> 0 and <= MaxHoursGoalMinutes))
                    throw new InvalidOperationException("learning_path.hours_goal_out_of_range");
                return new PathFormSpec(form, [], hoursGoalMinutes);

            default:
                throw new InvalidOperationException("learning_path.form_data_mismatch");
        }
    }
}
