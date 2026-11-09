// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components;

namespace FlowOS.Tests.Component;

public sealed class ListCaptionTests
{
    [Fact]
    public void ACollectionWithinTheLimit_IsJoinedWholeWithNoCount() =>
        Assert.Equal("Hatha, Iyengar", ListCaption.Capped(["Hatha", "Iyengar"]));

    [Fact]
    public void ALongerCollection_ShowsTheFirstFewAndTheCountOfTheRest() =>
        Assert.Equal("Hatha, Iyengar · +12", ListCaption.Capped([.. new[] { "Hatha", "Iyengar" }, .. Enumerable.Range(0, 12).Select(i => "D" + i)]));

    [Fact]
    public void TheSeparatorAndTheLimitAreTheCallers()
    {
        Assert.Equal("A · B · C · +1", ListCaption.Capped(["A", "B", "C", "D"], 3, " · "));
        Assert.Equal("A", ListCaption.Capped(["A"], 1));
    }

    [Fact]
    public void AnEmptyCollection_IsAnEmptyLine() =>
        Assert.Equal(string.Empty, ListCaption.Capped([]));
}
