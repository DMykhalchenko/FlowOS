// SPDX-License-Identifier: Apache-2.0
using System.Text;
using FlowOS.Modules.Integrations.Application.PowerSchedule;
using FlowOS.Modules.Integrations.Infrastructure.PowerSchedule;
using Xunit;

namespace FlowOS.Tests.Unit.Integrations.Infrastructure.PowerSchedule;

// The shape is the one measured on 2026-11-14 in Baskerville42/outage-data-ua (schema 1.0.0): region file → fact.data[<epoch of a local
// midnight>][<queue key>][<hour 1..24>] = yes | no | first | second | maybe | mfirst | msecond.
public sealed class OutageDataUaParserTests
{
    private const long Nov14Midnight = 1794607200; // 2026-11-14 00:00 Europe/Kyiv
    private static readonly DateOnly Nov14 = new(2026, 11, 14);

    internal static string File(string dayJson, string? update = "13.11.2026 21:47", string schema = "1.0.0", string regionId = "kyiv") =>
        "{\"regionId\":\"" + regionId + "\",\"lastUpdated\":\"2026-11-14T13:36:04.005Z\",\"meta\":{\"schemaVersion\":\"" + schema + "\"},"
        + "\"fact\":{\"data\":{\"" + Nov14Midnight + "\":" + dayJson + "},\"update\":" + (update is null ? "null" : "\"" + update + "\"") + ",\"today\":" + Nov14Midnight + "}}";

    internal static string Queue(params (int Hour, string Value)[] off)
    {
        var map = off.ToDictionary(o => o.Hour, o => o.Value);
        var cells = Enumerable.Range(1, 24).Select(h => $"\"{h}\":\"{(map.TryGetValue(h, out var v) ? v : "yes")}\"");
        return "{" + string.Join(",", cells) + "}";
    }

    private static IReadOnlyList<PowerOutageWindow> WindowsOf(PowerRegionSchedule schedule, string queue) => schedule.Days[Nov14][queue];

    [Fact]
    public void AWholeHourOff_IsOneWindow_AndAdjacentHoursMerge()
    {
        var json = File("{\"GPV1.1\":" + Queue((19, "no"), (20, "no")) + "}");

        var schedule = OutageDataUaParser.Parse(json)!;

        Assert.Equal("kyiv", schedule.RegionId);
        Assert.Equal([new PowerOutageWindow(18 * 60, 20 * 60)], WindowsOf(schedule, "GPV1.1"));
    }

    [Fact]
    public void HalfHours_AreRead_AndAHalfThenAWholeHourMerge()
    {
        // 01:00–01:30 is hour 2 "first"; 17:30–18:00 is hour 18 "second", then 18:00–19:00 is hour 19 "no".
        var json = File("{\"GPV1.1\":" + Queue((2, "first"), (18, "second"), (19, "no")) + "}");

        var windows = WindowsOf(OutageDataUaParser.Parse(json)!, "GPV1.1");

        Assert.Equal([new PowerOutageWindow(60, 90), new PowerOutageWindow(17 * 60 + 30, 19 * 60)], windows);
    }

    [Fact]
    public void TheLastHour_EndsAtTheEndOfTheDay()
    {
        var json = File("{\"GPV1.1\":" + Queue((24, "no")) + "}");

        Assert.Equal([new PowerOutageWindow(23 * 60, 24 * 60)], WindowsOf(OutageDataUaParser.Parse(json)!, "GPV1.1"));
    }

    [Fact]
    public void APossibleOutage_IsNotAScheduledOne()
    {
        var json = File("{\"GPV1.1\":" + Queue((5, "maybe"), (6, "mfirst"), (7, "msecond")) + "}");

        Assert.Empty(WindowsOf(OutageDataUaParser.Parse(json)!, "GPV1.1"));
    }

    [Fact]
    public void AnUnknownCellValue_LeavesThatQueueOut_AndKeepsTheOthers()
    {
        var json = File("{\"GPV1.1\":" + Queue((5, "blackout")) + ",\"GPV1.2\":" + Queue((9, "no")) + "}");

        var schedule = OutageDataUaParser.Parse(json)!;

        Assert.False(schedule.Days[Nov14].ContainsKey("GPV1.1"));
        Assert.Equal([new PowerOutageWindow(8 * 60, 9 * 60)], WindowsOf(schedule, "GPV1.2"));
        Assert.Equal(["GPV1.1", "GPV1.2"], schedule.Queues);
    }

    [Fact]
    public void AMissingHour_LeavesThatQueueOut()
    {
        var json = File("{\"GPV1.1\":{\"1\":\"yes\",\"2\":\"no\"}}");

        Assert.False(OutageDataUaParser.Parse(json)!.Days[Nov14].ContainsKey("GPV1.1"));
    }

    [Fact]
    public void TheDay_IsTheKyivDateOfTheKey_AndThePublicationIsKyivTime()
    {
        var schedule = OutageDataUaParser.Parse(File("{\"GPV1.1\":" + Queue() + "}"))!;

        Assert.Contains(Nov14, schedule.Days.Keys);
        // 13.11.2026 21:47 in Kyiv (UTC+2) is 19:47 UTC.
        Assert.Equal(new DateTimeOffset(2026, 11, 13, 19, 47, 0, TimeSpan.Zero), schedule.PublishedAt);
    }

    [Theory]
    [InlineData("2.0.0", "13.11.2026 21:47")]
    [InlineData("1.0.0", null)]
    [InlineData("1.0.0", "yesterday evening")]
    public void ADriftedFile_IsNotRead(string schema, string? update)
    {
        Assert.Null(OutageDataUaParser.Parse(File("{\"GPV1.1\":" + Queue() + "}", update, schema)));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("[]")]
    public void NonsenseIsNotRead(string json)
    {
        Assert.Null(OutageDataUaParser.Parse(json));
    }

    [Fact]
    public void ARealRegionShape_WithManyQueues_IsRead()
    {
        var sb = new StringBuilder("{");
        for (var n = 1; n <= 60; n++)
            sb.Append($"\"GPV{n}.1\":{Queue((n % 24 + 1, "no"))},\"GPV{n}.2\":{Queue()},");
        sb.Length--;
        sb.Append('}');

        var schedule = OutageDataUaParser.Parse(File(sb.ToString()))!;

        Assert.Equal(120, schedule.Queues.Count);
        Assert.Equal(120, schedule.Days[Nov14].Count);
    }
}
