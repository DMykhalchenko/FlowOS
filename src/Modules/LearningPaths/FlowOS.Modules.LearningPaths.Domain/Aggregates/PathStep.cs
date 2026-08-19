// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;

namespace FlowOS.Modules.LearningPaths.Domain.Aggregates;

/// <summary>
/// An ordered step within a LearningPath. References a content lesson and/or a class type by value —
/// no cross-context EF navigation; cross-context reads go through query contracts.
/// </summary>
public sealed class PathStep
{
    public StepId Id { get; private set; }
    public int Order { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public Guid? ContentPageId { get; private set; }
    public Guid? ClassTypeId { get; private set; }
    public bool IsRequired { get; private set; }

    // Required by EF Core.
    private PathStep() { }

    internal PathStep(StepId id, int order, string title, Guid? contentPageId, Guid? classTypeId, bool isRequired)
    {
        Id = id;
        Order = order;
        Title = title;
        ContentPageId = contentPageId;
        ClassTypeId = classTypeId;
        IsRequired = isRequired;
    }

    internal void SetOrder(int order) => Order = order;
}
