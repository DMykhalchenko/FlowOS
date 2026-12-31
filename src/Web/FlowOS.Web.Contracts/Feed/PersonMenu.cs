// SPDX-License-Identifier: Apache-2.0
using System.Text.Json.Serialization;

namespace FlowOS.Web.Feed;

// What «Меню» draws of a person's places, ready to draw: the words are in the reader's language and the release flags are already applied (#13900). It crosses the first-party API as it is, so it holds data alone.

// The content of one place (boards MenuPlacesSpace, MenuPlacesTeach; D52-N21): two pills under the card and tiles by group, a count only on an action (D52-N7). A row exists only for a page the person holds.
public sealed record MenuRow(string Label, string Href, int? Count = null);

// A tile of one row leads to its page; a tile of several opens their rows in the same sheet (board MenuPlacesSpaceGroup).
public sealed record MenuTile(string Key, string Title, string Sub, string Icon, IReadOnlyList<MenuRow> Rows)
{
    [JsonIgnore]
    public int Waiting => Rows.Sum(r => r.Count ?? 0);
}

// Schedule is what the card above the tiles stands for: found by the search, not drawn as a pill.
public sealed record MenuAll(IReadOnlyList<MenuRow> Schedule, IReadOnlyList<MenuRow> Pills, IReadOnlyList<MenuTile> Tiles);

// The head of a space block is its mark — the logo when the space has one, its monogram otherwise (#9147); the name is the mark's label.
public sealed record MenuSpace(string Name, string? LogoRef, MenuAll All, int PaymentsWaiting = 0, bool ViewerIsAdministrator = false);

// D52-P11 (#10630, board MenuPlacesStudentProfile): «Профіль · N з M ›» at the right of a place's heading while that role's profile is not complete. Null = not read
// (then nothing is drawn, never «0 з 5»). The student's opens their profile checklist; a teacher's and a space's open their visibility checklist.
public sealed record MenuProfileCount(int Done, int Total)
{
    [JsonIgnore]
    public bool IsComplete => Done >= Total;
}

// What the person's block says beside the name and the photo the shell already has. The address is a CONFIRMED one only, never the e-mail claim (#12190).
public sealed record MenuPerson(string? City, string? ConfirmedEmail, string? OwnProfileHref);

// `Teaches`: the person holds the teacher role (#12009). `AsksForTeachers`: «Запити» is released (Release.Relationships.Seek).
public sealed record PersonMenu(
    MenuSpace? Space,
    MenuAll? Teaching,
    bool Teaches,
    MenuFacts Facts,
    MenuPerson? Person = null,
    bool AsksForTeachers = false,
    MenuProfileCount? LearnProfile = null,
    MenuProfileCount? TeachProfile = null,
    MenuProfileCount? SpaceProfile = null)
{
    public static readonly PersonMenu Empty = new(null, null, false, MenuFacts.Empty);
}
