// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Notifications;

/// <summary>What asks: the kind draws the row its own way (which part is bold, what is never cut).</summary>
public enum MyActionKind
{
    /// <summary>A stored action, or the person's own unpaid booking.</summary>
    Item = 0,
    Reflection = 1,
    Membership = 2,
    ProCard = 3,
    PaymentLimit = 4,
    Profile = 5,

    /// <summary>The two rows about the browser the page is open in; only the web has them.</summary>
    DevicePush = 6,
    DeviceOffline = 7,
}

/// <summary>
/// One row of «Потребує дії» as it is read (#13856): the words are the host's, in the language of the reader, so the web and the app ask the same thing the same way.
/// <c>WordsFirst</c> says that <c>When</c> is not a time but words, which may be cut. <c>Opens</c> says the row is a control.
/// For a reader that is not a page of the host the row also says where it leads: to the class <c>ClassId</c>, or to the page <c>Href</c> of the web.
/// <c>ReflectOn</c> is the finished class a <see cref="MyActionKind.Reflection"/> asks about, for a reader that draws the question itself (#13864).
/// </summary>
public sealed record MyAction(
    MyActionKind Kind,
    string Tone,
    string? Glyph,
    string? Icon,
    string? When,
    string? Name,
    string Pill,
    bool Opens = true,
    string? Caption = null,
    string? Note = null,
    string? Figure = null,
    bool WordsFirst = false,
    string? ActionType = null,
    Guid? ClassId = null,
    string? Href = null,
    Guid? ReflectOn = null);
