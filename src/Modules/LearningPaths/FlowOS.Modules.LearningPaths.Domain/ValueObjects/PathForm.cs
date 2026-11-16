// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.LearningPaths.Domain.ValueObjects;

/// <summary>D20-L1 (DEC-246): how a plan shows progress — segments «4 з 8» (Steps), named levels (Levels), or a bar to a goal in minutes (Hours).
/// Persisted as its name, so the order here is not a storage order; Steps is the form every plan had before the form existed.</summary>
public enum PathForm
{
    Steps = 0,
    Levels = 1,
    Hours = 2,
}
