// SPDX-License-Identifier: Apache-2.0
using FlowOS.UI.E2E.Tests.Infrastructure.Help;
using FlowOS.Web.Help;

namespace FlowOS.UI.E2E.Tests.Infrastructure.Clip;

/// <summary>One step of a scenario. <see cref="Id"/> is the step's own id when the scenario gives one, else its number.</summary>
public sealed record ClipStep(string Id, IReadOnlyList<ClipAction> Actions);

/// <summary>
/// What a take walks (#11802): the page it opens, the catalogue state its data comes from, and the steps. It is read from a help article (<see cref="FromArticle"/>) or from a file kept outside the repository
/// (<see cref="ClipScenarioParser"/>); the repository holds neither the text of a scenario nor what it produces.
/// </summary>
public sealed record ClipScenario(string Name, string Route, string State, IReadOnlyList<string> Overlays, bool Student, IReadOnlyList<ClipStep> Steps)
{
    public const int PauseAfterArticleStepMs = 1200;

    /// <summary>
    /// An article's chains are cumulative (step 4 is step 3 plus one click), so a take walks ONE continuous pass: each step does only what its chain adds to the previous step's. A chain that does not continue the previous one is
    /// not a pass and is refused, naming the step. Every step ends in a pause, as a person lets a screen be read.
    /// </summary>
    public static ClipScenario FromArticle(HelpArticle article)
    {
        IReadOnlyList<string> done = [];
        var steps = new List<ClipStep>();
        foreach (var step in article.Steps)
        {
            var wanted = step.Do is null ? [] : ClipAction.Split(step.Do);
            if (wanted.Count < done.Count || !wanted.Take(done.Count).SequenceEqual(done))
                throw new FormatException($"clip.not_continuous: step {step.Number} of '{article.Slug}' does not continue the actions of the step before it");

            var actions = wanted.Skip(done.Count).Select(ClipAction.Parse).ToList();
            actions.Add(new ClipAction(ClipActionKind.Pause, Number: PauseAfterArticleStepMs));
            steps.Add(new ClipStep(step.Number.ToString(System.Globalization.CultureInfo.InvariantCulture), actions));
            done = wanted;
        }

        return new ClipScenario(article.Slug, article.Route, HelpArticleStates.StateOf(article), article.Overlays ?? [], article.Role == HelpRole.Learning, steps);
    }
}
