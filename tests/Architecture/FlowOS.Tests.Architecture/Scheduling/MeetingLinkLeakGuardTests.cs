using FlowOS.BuildingBlocks.Domain.Online;
using System.Reflection;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Tests.Architecture.Scheduling;

/// <summary>
/// #6978 / DEC-163 — an online class's meeting link is shown only to a confirmed participant (inside the join
/// window) and to the class's host staff. It must reach no public page, feed, calendar, announcement, event or
/// log, and the way it would leak is not a bad query: it is a NEW public member that happens to carry it, on a DTO
/// or event some reader already maps through (INV-SCH-007 shows readers are application-enforced, which is a known
/// fragility). So the rule is structural: no public member of a Scheduling Application, Scheduling Domain or Web
/// type may be a <see cref="MeetingLink"/> or be named for one, except the aggregate that owns it and the commands
/// that carry it IN, and the guarded join-link result that carries it OUT to an authorised viewer.
///
/// <para>A later slice that adds a deliberate reader (the guarded join-link query's DTO, the host's edit read) adds
/// that type to <see cref="Allowed"/> in the same change — which is the review prompt this test exists to cause.</para>
/// </summary>
public sealed class MeetingLinkLeakGuardTests
{
    private static readonly Assembly[] Scanned =
    [
        typeof(ScheduleSlotDto).Assembly,
        typeof(ScheduleSlot).Assembly,
        typeof(FlowOS.Web.Scheduling.SlotFeedItem).Assembly,
        typeof(FlowOS.Web.Feed.FeedGroup).Assembly,
        typeof(FlowOS.Web.Feed.FeedGroupPolicy).Assembly,
    ];

    // The owner of the value, and the inputs that carry it IN. Anything else needs a deliberate entry here.
    private static readonly HashSet<string> Allowed =
    [
        typeof(ScheduleSlot).FullName!,
        typeof(MeetingLink).FullName!,
        typeof(CreateScheduleSlotCommand).FullName!,
        // #7860 — the wizard's draft is an INPUT that carries the link in, born online like the single-class create.
        typeof(CreateScheduleSlotDraftCommand).FullName!,
        // #7431 S6b — the teacher's request to a studio is an INPUT that carries her own online link IN (draft, then send); nothing reads it back out through this type.
        typeof(FlowOS.Web.Scheduling.HostingRequestDraft).FullName!,
        // #8266 c — the teacher REOPENS her own draft of a request: the revision carries the link IN, and the two reads carry it OUT to her alone (the query is owner-checked and answers null for
        // anyone else and for a draft already sent; the draft is tenant-less, so no studio read can reach it). On no feed, calendar, public page or event.
        typeof(ReviseHostingRequestDraftCommand).FullName!,
        typeof(HostingRequestDraftDetailDto).FullName!,
        typeof(FlowOS.Web.Scheduling.HostingRequestDraftDetail).FullName!,
        typeof(UpdateScheduleSlotCommand).FullName!,
        // #6978 slice 5 — the series create is an INPUT that carries the link in, exactly like the single-class create.
        typeof(CreateSlotSeriesCommand).FullName!,
        // #8531 — the wizard's draft of a repeating class is an INPUT that carries the link in, like the single draft above.
        typeof(CreateSlotSeriesDraftCommand).FullName!,
        typeof(SetSlotMeetingLinkCommand).FullName!,
        // #7384 — moving a class online carries the link IN, like the repair above; nothing reads it back out.
        typeof(MoveSlotOnlineCommand).FullName!,
        // #7389 — the cancel-a-rental operation carries the teacher's link IN to MoveSlotOnline; it is a command, nothing reads it back.
        typeof(FlowOS.Web.Leasing.CancelHallRentalOperationCommand).FullName!,
        // #13161 — the teacher's own default room, offered back to that teacher alone on their cancel sheet (the client resolves it from the signed-in actor's profile), like ClassDefaults below.
        typeof(FlowOS.Web.Leasing.TeacherRentalCancellation).FullName!,
        // #6978 slice 4 — the guarded join-link read's result: the one shape a link leaves OnlineJoinClient in, and
        // only for a confirmed participant inside the join window or for the class's host staff.
        typeof(FlowOS.Web.Booking.OnlineJoinResult).FullName!,
        // #6957 / DEC-165 slice b — the owner's own default room, read only by that owner's settings and the create
        // form (ClassDefaultsClient); it is on no DTO, event, feed or public surface.
        typeof(FlowOS.Web.Scheduling.ClassDefaults).FullName!,
        // #7317 S3a — the event wizard's own form model carries the link the host typed IN, mapped onto
        // CreateScheduleSlotCommand at save (S5). It is server-side Blazor circuit state, on no DTO, event, feed or
        // public surface — the same «carries it in» case as the draft/create commands above.
        typeof(FlowOS.Web.Scheduling.EventWizardModel).FullName!,
        // #7422 — a hosting request carries the teacher's proposed online link IN (SendSlotHostingRequestCommand),
        // and the aggregate holds it until Confirm mints the slot. SlotHostingRequest is tenant-owned by the
        // confirming studio and read only by that studio (host staff, DEC-163) and the requesting teacher — never
        // on a shared DTO, event (the events carry no ProposedClass) or feed row.
        typeof(SendSlotHostingRequestCommand).FullName!,
        typeof(FlowOS.Modules.Scheduling.Domain.Entities.SlotHostingRequest).FullName!,
    ];

    private static bool IsLinkBearing(Type type, string name) =>
        Unwrap(type) == typeof(MeetingLink)
        || name.Contains("MeetingLink", StringComparison.OrdinalIgnoreCase)
        || name.Contains("JoinLink", StringComparison.OrdinalIgnoreCase);

    private static Type Unwrap(Type type) => Nullable.GetUnderlyingType(type) ?? type;

    private static IEnumerable<string> Carriers() =>
        Scanned
            .SelectMany(SafeTypes)
            .Where(t => t.IsPublic || t.IsNestedPublic)
            .SelectMany(t => PublicMembers(t).Where(m => IsLinkBearing(m.Type, m.Name)).Select(_ => t.FullName!))
            .Distinct();

    [Fact]
    public void NoPublicReaderShapeCarriesTheMeetingLink()
    {
        var offenders = Carriers().Where(t => !Allowed.Contains(t)).OrderBy(t => t).ToList();

        Assert.True(
            offenders.Count == 0,
            "These public types carry a MeetingLink (or a member named for one) and are not on the allowlist. " +
            "The link is for confirmed participants and host staff only (DEC-163) — a shared DTO, event, page model " +
            "or feed row must never hold it. If a type is a deliberate, guarded reader, add it to Allowed in the same " +
            "change:\n" + string.Join("\n", offenders));
    }

    // The scan above would pass vacuously if the reflection shape stopped matching anything (a rename, a different
    // member kind). Pin that it still FINDS the known carriers, so "no offenders" means something.
    [Fact]
    public void TheScanStillFindsTheKnownCarriers()
    {
        var found = Carriers().ToHashSet();

        foreach (var known in Allowed.Where(a => a != typeof(MeetingLink).FullName))
            Assert.Contains(known, found);
    }

    [Fact]
    public void TheSharedSlotDto_CarriesTheFormatButNeverTheLink()
    {
        var members = PublicMembers(typeof(ScheduleSlotDto)).Select(m => m.Name).ToList();

        Assert.Contains("Format", members);
        Assert.DoesNotContain(members, n => n.Contains("Link", StringComparison.OrdinalIgnoreCase));
    }

    private static IEnumerable<(string Name, Type Type)> PublicMembers(Type type)
    {
        const BindingFlags flags = BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

        foreach (var p in type.GetProperties(flags))
            yield return (p.Name, p.PropertyType);
        foreach (var f in type.GetFields(flags))
            yield return (f.Name, f.FieldType);
        foreach (var c in type.GetConstructors())
            foreach (var parameter in c.GetParameters())
                yield return (parameter.Name ?? string.Empty, parameter.ParameterType);
    }

    private static IEnumerable<Type> SafeTypes(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException e)
        {
            return e.Types.Where(t => t is not null)!;
        }
    }
}
