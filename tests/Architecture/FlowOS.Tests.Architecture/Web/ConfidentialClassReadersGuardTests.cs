// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

// #7673 (R4, layer 9) — «is this class confidential» is ONE function, and every surface that decides what a person may see about a class reads its total. A surface that read the leader's raw switch alone would show the names of a
// class that is confidential by default (a discipline of psychological support, a leader of veterans) as if it were an ordinary one, and nothing would fail. So the fact is held in two places:
//  1. the function itself is called from the slot and nowhere else — a second caller is a second opinion;
//  2. the list below names every surface that reads the total off the slot, and each must still say IsConfidential. A new surface is added to the list in the PR that writes it.
public sealed class ConfidentialClassReadersGuardTests
{
    // Where the total is read off the aggregate: the producers that put it on a DTO, and the Web clients that hold the aggregate. A reader of a DTO takes what these produced.
    private static readonly string[] Surfaces =
    [
        "src/Modules/Scheduling/FlowOS.Modules.Scheduling.Application/Queries/ScheduleSlotDto.cs",
        "src/Modules/Scheduling/FlowOS.Modules.Scheduling.Application/Queries/GetAvailableSlotsQuery.cs",
        "src/Modules/Scheduling/FlowOS.Modules.Scheduling.Application/Queries/GetPublicClassCalendarQuery.cs",
        "src/Modules/Scheduling/FlowOS.Modules.Scheduling.Application/Queries/GetSlotsByIdsQuery.cs",
        "src/Modules/Scheduling/FlowOS.Modules.Scheduling.Application/Queries/GetPublicOpenSlotsQuery.cs",
        "src/Modules/Scheduling/FlowOS.Modules.Scheduling.Application/Queries/GetEventDetailQuery.cs",
        "src/Web/FlowOS.Web/Notifications/ConfidentialClassNotice.cs",
        "src/Web/FlowOS.Web/Booking/ClassRosterClient.cs",
        "src/Web/FlowOS.Web/Booking/PublicBookingEndpoints.cs",
        "src/Web/FlowOS.Web/Booking/ActorSlotBooker.cs",
        "src/Web/FlowOS.Web/Conversations/SendToBookedClient.cs",
        "src/Web/FlowOS.Web/Scheduling/EventAccessClient.cs",
        "src/Web/FlowOS.Web/Scheduling/PublicScheduleClient.cs",
        "src/Web/FlowOS.Web/Telegram/TelegramBookingAdapter.cs",
    ];

    [Fact]
    public void EverySurfaceThatDecidesWhatIsSeenOfAClass_ReadsTheTotal()
    {
        var root = FindRepoRoot();
        var missing = Surfaces.Where(s => !File.Exists(Path.Combine(root, s)) || !Regex.IsMatch(File.ReadAllText(Path.Combine(root, s)), @"\bIsConfidential\b")).ToList();

        Assert.Empty(missing);
    }

    [Fact]
    public void TheFunction_IsCalledOnlyFromTheSlot()
    {
        var root = FindRepoRoot();
        var callers = Directory.EnumerateFiles(Path.Combine(root, "src"), "*.cs", SearchOption.AllDirectories)
            .Where(p => !p.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal) && !p.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Where(p => File.ReadAllText(p).Contains("ClassConfidentiality.IsConfidential(", StringComparison.Ordinal))
            .Select(p => Path.GetFileName(p))
            .ToList();

        Assert.Equal(["ScheduleSlot.cs"], callers);
    }

    private static string FindRepoRoot()
    {
        var envRoot = Environment.GetEnvironmentVariable("REPO_ROOT");
        if (envRoot is not null && File.Exists(Path.Combine(envRoot, "FlowOS.sln")))
            return envRoot;

        var current = AppContext.BaseDirectory;
        while (!string.IsNullOrWhiteSpace(current))
        {
            if (File.Exists(Path.Combine(current, "FlowOS.sln")))
                return current;

            current = Directory.GetParent(current)?.FullName ?? string.Empty;
        }

        throw new InvalidOperationException("The repository root (FlowOS.sln) was not found.");
    }
}
