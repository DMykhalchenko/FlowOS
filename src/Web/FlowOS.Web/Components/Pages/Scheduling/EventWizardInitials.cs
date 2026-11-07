// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Scheduling;

namespace FlowOS.Web.Components.Pages.Scheduling;

// The chip of the class's cover (boards DeskWizard, EventReview, EditOverview): the first letters of the first two words that start with a letter,
// «Простір Дихання» → «ПД». A request names the studio asked; otherwise the organiser; with neither, the class's own title.
internal static class EventWizardInitials
{
    internal static string Of(EventWizardModel model, string? organiserName)
    {
        var from = model.IsRequest && !string.IsNullOrWhiteSpace(model.RequestedStudioName)
            ? model.RequestedStudioName
            : string.IsNullOrWhiteSpace(organiserName) ? model.Title : organiserName;
        var letters = string.Concat((from ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(word => word.FirstOrDefault(char.IsLetter)).Where(c => c != default).Take(2));
        return letters.Length == 0 ? "·" : letters.ToUpperInvariant();
    }
}
