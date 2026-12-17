// SPDX-License-Identifier: Apache-2.0
using Xunit;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// #10012, DEC-139 — the booking handlers take <c>ISlotHidingGate</c> as an OPTIONAL constructor argument (forty-odd direct constructions exist), so a host that forgot to register it would silently book a hidden person's
/// class. This pins that the composition root registers it, and that every create-style booking handler still asks it.
/// </summary>
public sealed class SlotHidingGateRegistrationGuardTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    [Fact]
    public void TheCompositionRootRegistersTheGate()
    {
        var root = Path.Combine(RepoRoot, "src/Web/FlowOS.Web");
        var composition = string.Join(
            '\n',
            new[] { Path.Combine(root, "Program.cs") }.Concat(Directory.GetFiles(root, "*WebExtensions.cs", SearchOption.AllDirectories)).Select(File.ReadAllText));

        Assert.Contains("ISlotHidingGate, FlowOS.Web.Adapters.SlotHidingGate", composition, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("CreateBookingCommand.cs")]
    [InlineData("CreateBookingForActorOnTenantSlotCommand.cs")]
    [InlineData("CreateVenuelessBookingCommand.cs")]
    [InlineData("JoinWaitlistCommand.cs")]
    public void EveryCreateStyleBookingHandlerAsksTheGate(string file)
    {
        var text = File.ReadAllText(Path.Combine(RepoRoot, "src/Modules/Booking/FlowOS.Modules.Booking.Application/Commands", file));

        Assert.Contains("_hidingGate.IsHiddenAsync(command.SlotId", text, StringComparison.Ordinal);
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("FlowOS.sln not found above the test assembly.");
    }
}
