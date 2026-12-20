// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Scheduling;

// One part of a class as the wizard holds it. LeaderId null on a part after the first means «whoever leads the class»: the teacher is chosen at step 4, after the parts.
public sealed record WizardPart(string Discipline, Guid? LeaderId, int Minutes);

// #7669 (D16-W1, D52-E6) — «Складники практики». The first part IS the class: its discipline and leader are Discipline and InstructorId, so the two can never disagree with the
// domain's rule that part 0 equals the class. Only the parts after it are stored, with the minutes of the first; a class of several parts is exactly as long as their sum.
public sealed partial class EventWizardModel
{
    public const int MaxParts = 6;
    public const int MaxDisciplines = 2;
    public static readonly IReadOnlyList<int> PartDurationChoices = [15, 20, 30, 45, 60];
    public const int DefaultPartMinutes = 30;

    private readonly List<WizardPart> _moreParts = [];
    private int _firstPartMinutes;

    // The class came with stored parts: an edit that leaves one part must still send it, or the old list would stay.
    private bool _storedInParts;

    public bool HasParts => _moreParts.Count > 0;

    public bool CanAddPart => !IsRequest && _moreParts.Count + 1 < MaxParts;

    public IReadOnlyList<WizardPart> Parts =>
        [new WizardPart(Discipline, InstructorId, HasParts ? _firstPartMinutes : DurationMinutes), .. _moreParts];

    // What a save sends: null leaves a class without a parts list as it is. A request to another studio carries one discipline only.
    public IReadOnlyList<WizardPart>? PartsToSave =>
        IsRequest || !(HasParts || _storedInParts)
            ? null
            : [.. Parts.Select(part => part with { LeaderId = IsPersonal ? null : part.LeaderId ?? InstructorId })];

    public void AddPart(WizardPart part)
    {
        if (!CanAddPart)
            return;

        if (!HasParts)
            _firstPartMinutes = DurationMinutes;
        _moreParts.Add(part);
    }

    public void SetPart(int index, WizardPart part)
    {
        if (index == 0)
        {
            Discipline = part.Discipline;
            InstructorId = part.LeaderId;
            if (HasParts)
                _firstPartMinutes = part.Minutes;
            else
                DurationMinutes = part.Minutes;
        }
        else if (index <= _moreParts.Count)
        {
            _moreParts[index - 1] = part;
        }
    }

    // Removing the first part promotes the second: it becomes the class's discipline and leader. The only part is never removed.
    public void RemovePart(int index)
    {
        if (!HasParts || index < 0 || index > _moreParts.Count)
            return;

        var rest = DurationMinutes - Parts[index].Minutes;
        if (index == 0)
        {
            var next = _moreParts[0];
            _moreParts.RemoveAt(0);
            Discipline = next.Discipline;
            InstructorId = next.LeaderId ?? InstructorId;
            _firstPartMinutes = next.Minutes;
        }
        else
        {
            _moreParts.RemoveAt(index - 1);
        }

        if (!HasParts)
            DurationMinutes = rest;
    }

    // The disciplines the class already has apart from the part being edited: with two of them, only these can be chosen (null index = a new part).
    public IReadOnlyList<string> DisciplinesBesides(int? index) =>
        [.. Parts.Where((part, i) => i != index && !string.IsNullOrEmpty(part.Discipline)).Select(part => part.Discipline).Distinct(StringComparer.OrdinalIgnoreCase)];

    private void ReadParts(IReadOnlyList<WizardPart>? parts)
    {
        if (parts is null || parts.Count == 0)
            return;

        _storedInParts = true;
        _firstPartMinutes = parts[0].Minutes;
        _moreParts.AddRange(parts.Skip(1));
    }
}
