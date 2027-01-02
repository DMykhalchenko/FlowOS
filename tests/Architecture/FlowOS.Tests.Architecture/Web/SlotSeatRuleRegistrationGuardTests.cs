// SPDX-License-Identifier: Apache-2.0
using Xunit;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// #14124 — the handlers that count seats take <c>ISlotSeatRule</c> as an OPTIONAL constructor argument, so a host that forgot to register it would silently book an individual hybrid class twice. This pins that the
/// composition root registers it, and that every handler that counts seats for a class format still asks it.
/// </summary>
public sealed class SlotSeatRuleRegistrationGuardTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    [Fact]
    public void TheCompositionRootRegistersTheRule()
    {
        Assert.Contains("ISlotSeatRule, FlowOS.Web.Adapters.SlotSeatRule", CompositionRootText.Read(RepoRoot), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("CreateBookingCommand.cs", 1)]
    [InlineData("CreateWalkInBookingCommand.cs", 1)]
    [InlineData("CreateBookingForActorOnTenantSlotCommand.cs", 1)]
    [InlineData("CreateVenuelessBookingCommand.cs", 1)]
    [InlineData("BookingInvitationCommands.cs", 2)]
    [InlineData("BookingTransferProposalCommands.cs", 2)]
    public void EveryHandlerThatTakesASeatAsksTheRule(string file, int handlers)
    {
        var text = File.ReadAllText(Path.Combine(RepoRoot, "src/Modules/Booking/FlowOS.Modules.Booking.Application/Commands", file));

        Assert.Equal(handlers, text.Split("_seatRule.SeatFormatAsync(").Length - 1);
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("FlowOS.sln not found above the test assembly.");
    }
}
