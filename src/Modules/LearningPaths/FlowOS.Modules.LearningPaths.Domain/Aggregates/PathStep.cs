// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;

namespace FlowOS.Modules.LearningPaths.Domain.Aggregates;

/// <summary>
/// An ordered step within a LearningPath. References a content lesson and/or a class type by value —
/// no cross-context EF navigation; cross-context reads go through query contracts.
/// </summary>
public sealed class PathStep
{
    public const int MaxDisciplineKeyLength = 100;

    public StepId Id { get; private set; }
    public int Order { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public Guid? ContentPageId { get; private set; }
    public Guid? ClassTypeId { get; private set; }
    public bool IsRequired { get; private set; }

    /// <summary>D20-L3 (#7392): the discipline a class must be of to close this step on its own — «any class of vinyasa». Null: the step
    /// is closed by hand (content, practice). A key as <c>ActOccurrence.Discipline</c> carries it, never a catalogue id.</summary>
    public string? DisciplineKey { get; private set; }

    // Required by EF Core.
    private PathStep() { }

    internal PathStep(StepId id, int order, string title, Guid? contentPageId, Guid? classTypeId, bool isRequired, string? disciplineKey)
    {
        Id = id;
        Order = order;
        Title = title;
        ContentPageId = contentPageId;
        ClassTypeId = classTypeId;
        IsRequired = isRequired;
        DisciplineKey = disciplineKey;
    }

    internal void SetOrder(int order) => Order = order;

    internal void SetDiscipline(string? disciplineKey) => DisciplineKey = disciplineKey;
}
