// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components;
using Xunit;

namespace FlowOS.Tests.Component;

// The monogram of a space on the «Меню» card and on the space's plate (board Menu / DeskStudents): the first letters of the first two WORDS. A separator that stands alone is not a word — staging showed «Д·» for
// «Демо-стенд · перевірка бронювання».
public sealed class ShellSpaceNameStateTests
{
    [Theory]
    [InlineData("Простір Дихання", "ПД")]
    [InlineData("Демо-стенд · перевірка бронювання", "ДП")]
    [InlineData("Йога", "Й")]
    [InlineData("studio 54", "S5")]
    [InlineData("«Ліра» — центр", "ЛЦ")]
    [InlineData("  ", "?")]
    [InlineData("· ·", "?")]
    public void Monogram_TakesTheFirstLettersOfTheFirstTwoWords_NotOfASeparator(string name, string expected)
    {
        Assert.Equal(expected, ShellSpaceNameState.Monogram(name));
    }
}
