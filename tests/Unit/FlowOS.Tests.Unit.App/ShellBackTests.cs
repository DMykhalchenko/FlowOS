// SPDX-License-Identifier: Apache-2.0
using FlowOS.App.PlatformServices;
using Xunit;

namespace FlowOS.Tests.Unit.App;

// #13839 — «back» closes the sheet a link opened, and leaves the app only when none is open.
public sealed class ShellBackTests
{
    private readonly ShellBack _back = new();
    private readonly object _classes = new();
    private readonly object _events = new();
    private int _closed;

    private Task Close()
    {
        _closed++;
        return Task.CompletedTask;
    }

    [Fact]
    public async Task WithNoSheet_ThereIsNothingToClose()
    {
        _back.Set(_classes, null);

        await _back.CloseAsync();

        Assert.False(_back.HasOpen);
    }

    [Fact]
    public async Task AnOpenSheet_IsClosedByItsPage()
    {
        _back.Set(_classes, Close);

        await _back.CloseAsync();

        Assert.True(_back.HasOpen);
        Assert.Equal(1, _closed);
    }

    [Fact]
    public void ACategoryOfTheSettings_IsClosedByBack_AndLeavesTheDock()
    {
        _back.Set(_classes, Close, coversDock: false);
        Assert.True(_back.HasOpen);
        Assert.False(_back.CoversDock);

        _back.Set(_classes, Close);
        Assert.True(_back.CoversDock);

        _back.Set(_classes, null);
        Assert.False(_back.CoversDock);
    }

    [Fact]
    public void OnlyAChange_IsTold()
    {
        var told = 0;
        _back.Changed += () => told++;

        _back.Set(_classes, Close);
        _back.Set(_classes, Close);
        _back.Set(_classes, null);
        _back.Set(_classes, null);

        Assert.Equal(2, told);
    }

    [Fact]
    public void AWindowThatIsGone_LeavesNothingToTheNext()
    {
        _back.Set(_classes, Close);

        _back.Forget();

        Assert.False(_back.HasOpen);
    }

    [Fact]
    public void ThePageThatGoes_DoesNotTakeTheSheetOfTheOneThatCame()
    {
        _back.Set(_events, Close);
        _back.Set(_classes, Close);

        _back.Set(_events, null);

        Assert.True(_back.HasOpen);
    }
}
