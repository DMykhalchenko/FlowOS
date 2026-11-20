// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Web.Localization;
using FlowOS.Web.Notifications.ActionItems;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace FlowOS.Tests.Component;

// D52-T1 (#11005): a closed action row is one sentence of what was done. Every ActionItemType has its own; the generic «виконано» is the fallback no value reaches, so a type added
// tomorrow cannot ship with a text nobody wrote.
public class ActionItemDoneTextTests
{
    private const string Fallback = "MyNotifications.Action.DoneOther";

    private static ActionItemDto Item(ActionItemType type)
    {
        var now = new DateTimeOffset(2026, 11, 20, 12, 0, 0, TimeSpan.Zero);
        return new(Guid.NewGuid(), type, ActionItemSubjectKind.Slot, Guid.NewGuid(), null, now, null, ActionItemStatus.Done, now, false, null);
    }

    public static TheoryData<ActionItemType> EveryType() => new(Enum.GetValues<ActionItemType>());

    [Theory]
    [MemberData(nameof(EveryType))]
    public void EveryActionType_HasItsOwnClosedSentence_NotTheGenericFallback(ActionItemType type)
        => Assert.NotEqual(Fallback, ActionItemPresentation.DoneKey(Item(type)));

    [Fact]
    public void TheFallback_IsReachedByNoValueOfTheEnum_AndTheWalkCanFail()
    {
        Assert.DoesNotContain(Enum.GetValues<ActionItemType>(), t => ActionItemPresentation.DoneKey(Item(t)) == Fallback);

        // The control: a value the switch does not name lands in the fallback, so the walk above would catch a type added without its sentence.
        Assert.Equal(Fallback, ActionItemPresentation.DoneKey(Item((ActionItemType)9999)));
    }

    [Theory]
    [InlineData("en")]
    [InlineData("uk")]
    public void EveryClosedSentence_ResolvesInBothCultures_AndCarriesNoDash(string culture)
    {
        foreach (var type in Enum.GetValues<ActionItemType>())
        {
            var key = ActionItemPresentation.DoneKey(Item(type));
            var value = Localized(culture, key);

            Assert.False(value.ResourceNotFound, $"{type}: {key} has no {culture} text");
            Assert.DoesNotContain('—', value.Value);
            Assert.DoesNotContain(" - ", value.Value);
        }
    }

    [Fact]
    public void AnOverSettledOrder_IsClosedAsRecorded_NotAsReturned()
    {
        Assert.Equal("MyNotifications.Action.DoneRecord", ActionItemPresentation.DoneKey(Item(ActionItemType.OverSettled)));
        Assert.Equal("MyNotifications.Action.DoneRefund", ActionItemPresentation.DoneKey(Item(ActionItemType.RefundOwed)));
        Assert.Equal("записано", Localized("uk", "MyNotifications.Action.DoneRecord").Value);
    }

    [Fact]
    public void AnAlarmItems_StartIsItsVisibleFromMinusTheThreshold()
    {
        var since = new DateTimeOffset(2026, 11, 20, 12, 5, 0, TimeSpan.Zero);
        var item = Item(ActionItemType.AlarmUnended) with { VisibleFromUtc = since + FlowOS.Web.Scheduling.AlarmConsumerSweeper.UnendedAfter };

        Assert.Equal(since, ActionItemPresentation.AlarmSinceOf(item));
    }

    private static LocalizedString Localized(string culture, string key)
    {
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo(culture);
            var factory = new ResourceManagerStringLocalizerFactory(
                Options.Create(new LocalizationOptions { ResourcesPath = "Resources" }),
                NullLoggerFactory.Instance);
            return new StringLocalizer<SharedResource>(factory)[key];
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }
}
