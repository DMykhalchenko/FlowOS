// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Scheduling;

/// <summary>What the family part of the app's sheet says about the class the view on screen draws.</summary>
public sealed record FamilyViewFacts(string Title, DateTimeOffset StartUtc, string SpaceName, DateTimeOffset? FreeUntilUtc, bool OwnBooked);

/// <summary>#14075 — the sheet on screen (booked or not booked) as the family part of it sees it.</summary>
public interface IFamilyView
{
    /// <summary>Null while the view has no class to show.</summary>
    FamilyViewFacts? FamilyFacts { get; }

    /// <summary>Books the viewer themself, as picked in «Кого записати?».</summary>
    Task BookSelfAsync();

    /// <summary>A child was booked or cancelled: the view reads its class again.</summary>
    Task ChildrenChangedAsync();

    /// <summary>The children of the class have been read, or read again.</summary>
    void FamilyRead();

    /// <summary>«Кого записати?» or a child's cancellation covers the view (true) or has left it: its dock keys leave and come back.</summary>
    void Cover(bool covered);
}
