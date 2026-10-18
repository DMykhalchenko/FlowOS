// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Application;
using Xunit;

namespace FlowOS.Tests.Unit.Notifications.Application;

// D42-K-E2 / DEC-366 — the cleaner of a sender's display name removes exactly the control characters and the Unicode bidirectional controls. The
// code points are spelled as NUMBERS on purpose: a test of invisible characters must not contain them. Review of #7968: a handful of examples did not
// pin the set (dropping two of the twelve, or keeping two of five in a range, stayed green), so each one is a case, and the code points just outside the
// ranges are cases that must be KEPT, so a range written too wide fails too.
public sealed class EmailSenderNameTests
{
    // The 12 bidirectional controls: U+061C, U+200E, U+200F, U+202A–202E, U+2066–2069.
    public static TheoryData<int> BidirectionalControls =>
    [
        0x061C, 0x200E, 0x200F,
        0x202A, 0x202B, 0x202C, 0x202D, 0x202E,
        0x2066, 0x2067, 0x2068, 0x2069,
    ];

    // The line and paragraph separators: some mail clients draw them as a line break, and a name has none (#7972).
    public static TheoryData<int> LineAndParagraphSeparators =>
    [
        0x2028, 0x2029,
    ];

    // The neighbours of those ranges and two format characters that are part of real names — none is removed. U+2027 and U+202F sit either side of the
    // 202A–202E range, U+2065 and U+206A either side of 2066–2069, U+061B and U+061D either side of U+061C.
    public static TheoryData<int> NotBidirectionalControls =>
    [
        0x061B, 0x061D,
        0x200C, 0x200D,
        0x2027, 0x202F,
        0x2065, 0x206A,
    ];

    private static string Around(int codePoint) => $"Олена{(char)codePoint}Марчук";

    [Theory]
    [MemberData(nameof(BidirectionalControls))]
    public void EachBidirectionalControl_IsRemoved_AndTheVisibleTextIsIntact(int codePoint)
        => Assert.Equal("ОленаМарчук", EmailSenderName.Clean(Around(codePoint)));

    [Theory]
    [MemberData(nameof(BidirectionalControls))]
    public void ABidirectionalControlAtEitherEnd_IsRemoved_NotLeftToTrim(int codePoint)
        => Assert.Equal("Олена", EmailSenderName.Clean($"{(char)codePoint}Олена{(char)codePoint}"));

    [Theory]
    [MemberData(nameof(LineAndParagraphSeparators))]
    public void ALineOrParagraphSeparator_IsRemoved_InTheMiddleAndAtEitherEnd(int codePoint)
    {
        Assert.Equal("ОленаМарчук", EmailSenderName.Clean(Around(codePoint)));
        Assert.Equal("Олена", EmailSenderName.Clean($"{(char)codePoint}Олена{(char)codePoint}"));
    }

    [Theory]
    [MemberData(nameof(NotBidirectionalControls))]
    public void ACodePointJustOutsideTheRanges_IsKept(int codePoint)
        => Assert.Equal(Around(codePoint), EmailSenderName.Clean(Around(codePoint)));

    [Theory]
    [InlineData(0x0000)]
    [InlineData(0x000A)]
    [InlineData(0x000D)]
    [InlineData(0x0085)]
    [InlineData(0x007F)]
    public void AControlCharacter_IsRemoved(int codePoint)
        => Assert.Equal("ОленаМарчук", EmailSenderName.Clean(Around(codePoint)));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void NothingReadable_IsNull(string? name)
        => Assert.Null(EmailSenderName.Clean(name));

    [Fact]
    public void ANameOfNothingButControls_IsNull()
        => Assert.Null(EmailSenderName.Clean($"{(char)0x202E}{(char)0x202C}{(char)0x000A}"));
}
