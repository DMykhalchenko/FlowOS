// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Student;

/// <summary>The outcome of a presence confirmation, so the form knows whether to go on to trust.</summary>
public enum ConfirmPresenceOutcome
{
    /// <summary>Recorded, or already was: read again and ask about trust.</summary>
    Confirmed,

    /// <summary>A host-recorded absence the participant may not overturn here (#3088).</summary>
    NotSelfCorrectable,

    /// <summary>Not sealed, window closed, or the act is gone: there is nothing to answer.</summary>
    Unavailable,

    /// <summary>An unexpected refusal; the person stays on the question with a notice.</summary>
    Failed,
}
