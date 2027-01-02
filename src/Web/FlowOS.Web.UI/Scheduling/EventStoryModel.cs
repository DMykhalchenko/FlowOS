// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Scheduling;

// #14115 (boards EventStory*, DeskEventStory) — what the teacher chose for the picture of her class. Nothing here is stored: the picture is drawn in the browser (wwwroot/js/story-card.js).
public enum StoryFont { Gentle, Plain, Bold }

public enum StoryInk { White, Sand, LightGreen, Dark }

public enum StoryPosition { Top, Middle, Bottom }

public enum StoryBackground { Green, Light, Dark }

public sealed record StoryStop(double At, string Colour);

/// <summary>The picture as the script draws it. It names no audience and not that the class is confidential (R2): there is no field for either.</summary>
public sealed record StoryPicture(
    string? Name, string Title, string? Own, IReadOnlyList<string> When, string? Place, string? Price, string Book, string Address,
    string Font, string Ink, IReadOnlyList<StoryStop> Stops, string? Photo, string Position, double? X, double? Y);

public sealed class EventStoryModel
{
    public const int OwnLineMaxLength = 80;

    private static readonly IReadOnlyDictionary<StoryInk, string> Inks = new Dictionary<StoryInk, string>
    {
        [StoryInk.White] = "#f9f5ee",
        [StoryInk.Sand] = "#e4cd96",
        [StoryInk.LightGreen] = "#bed0a0",
        [StoryInk.Dark] = "#2a2620",
    };

    private static readonly IReadOnlyDictionary<StoryBackground, IReadOnlyList<StoryStop>> Backgrounds = new Dictionary<StoryBackground, IReadOnlyList<StoryStop>>
    {
        [StoryBackground.Green] = [new(0, "#8a9a6a"), new(0.55, "#58733a"), new(1, "#3d4f2a")],
        [StoryBackground.Light] = [new(0, "#f4eee4"), new(1, "#d2c2a4")],
        [StoryBackground.Dark] = [new(0, "#4a463a"), new(1, "#211f1a")],
    };

    public static string ColourOf(StoryInk ink) => Inks[ink];

    public static IReadOnlyList<StoryStop> StopsOf(StoryBackground background) => Backgrounds[background];

    public required string Title { get; set; }

    public string? Name { get; init; }

    public required IReadOnlyList<string> When { get; init; }

    public string? Place { get; init; }

    public required string Price { get; init; }

    public required string Book { get; init; }

    /// <summary>The address drawn at the foot, bare: the mark travels in the link that was copied for the sticker.</summary>
    public required string Address { get; init; }

    public string OwnLine { get; set; } = string.Empty;

    public bool ShowsWhen { get; set; } = true;

    public bool ShowsPlace { get; set; } = true;

    public bool ShowsPrice { get; set; } = true;

    public StoryFont Font { get; set; } = StoryFont.Gentle;

    public StoryInk Ink { get; set; } = StoryInk.White;

    public StoryBackground Background { get; private set; } = StoryBackground.Green;

    /// <summary>One of the three places; null after the text was dragged to a place of its own.</summary>
    public StoryPosition? Position { get; private set; } = StoryPosition.Middle;

    public (double X, double Y)? Dragged { get; private set; }

    /// <summary>The name her framed photo is kept under in the browser; null while the picture stands on a ready background.</summary>
    public string? Photo { get; private set; }

    public int PhotosTaken { get; private set; }

    public void MoveTo(StoryPosition position)
    {
        Position = position;
        Dragged = null;
    }

    public void DragTo(double x, double y)
    {
        Position = null;
        Dragged = (x, y);
    }

    /// <summary>A ready background replaces the photo. Light text does not stay on the light one, nor dark text on a dark one.</summary>
    public void SetBackground(StoryBackground background)
    {
        Background = background;
        Photo = null;
        if (background == StoryBackground.Light)
            Ink = StoryInk.Dark;
        else if (Ink == StoryInk.Dark)
            Ink = StoryInk.White;
    }

    /// <summary>The key «Фон»: the next of the three; from a photo, back to the background that was there.</summary>
    public void NextBackground() => SetBackground(Photo is not null ? Background : (StoryBackground)(((int)Background + 1) % Backgrounds.Count));

    public void SetPhoto(string keptAs)
    {
        Photo = keptAs;
        PhotosTaken++;
        if (Ink == StoryInk.Dark)
            Ink = StoryInk.White;
    }

    public StoryPicture Draw() => new(
        Name, Title.Trim(), string.IsNullOrWhiteSpace(OwnLine) ? null : OwnLine.Trim(), ShowsWhen ? When : [], ShowsPlace ? Place : null, ShowsPrice ? Price : null, Book, Address,
        Font.ToString().ToLowerInvariant(), ColourOf(Ink), StopsOf(Background), Photo, (Position ?? StoryPosition.Middle).ToString().ToLowerInvariant(), Dragged?.X, Dragged?.Y);
}
