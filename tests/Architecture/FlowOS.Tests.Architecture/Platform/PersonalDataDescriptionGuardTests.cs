using System.Reflection;
using FlowOS.BuildingBlocks.Domain.Privacy;

namespace FlowOS.Tests.Architecture.Platform;

// #4618. An event that carries personal data and does not describe itself is a hole in every data
// export: the data is held, the obligation stands, and nothing anywhere fails. The compiler cannot
// see it, because "carries personal data" is a property of the field NAMES, not of a type.
//
// WHAT THIS GUARD DOES NOT CATCH, said here so nobody mistakes a green run for coverage. It matches
// events carrying DIRECTLY identifying fields — a name, an email, a phone. It cannot catch the much
// larger class of events that carry only an identifier (BookingCreated names a ClientId and nothing
// else) and whose export value is the ACTIVITY rather than any field on them. Those are personal data
// too, and whether each belongs in an export is a judgement no name-matching can make. The net for
// them is the per-module pass in #4618 and review, not this test. What this test buys is that the
// sharpest omission — an event holding somebody's email that no export ever reports — cannot be made
// silently.
public sealed class PersonalDataDescriptionGuardTests
{
    // Field names that are personal data on their own, whatever type carries them. Deliberately narrow
    // and specific: a bare "Name" would match TenantName, DisciplineName and ActTypeName, and a guard
    // that cries wolf is a guard somebody adds an exclusion to rather than reads.
    private static readonly string[] DirectlyIdentifyingNames =
    [
        "FirstName", "LastName", "FullName", "Email", "Phone", "PhoneNumber",
        "Address", "DateOfBirth", "BirthDate",
    ];

    // Measured, not guessed: run across every domain event in the tree, exactly three types match, and
    // these are the two that are deliberately not described. Both concern a person who has NEITHER an
    // account NOR a client row — a visitor who left an email in a form. PersonalDataSubject cannot
    // express such a subject, and the export is self-service for an authenticated actor, so there is no
    // file for these to go in. If a request path for unauthenticated subjects ever exists, this is the
    // list that has to change.
    private static readonly Dictionary<string, string> NotDescribed = new(StringComparer.Ordinal)
    {
        ["ConversionLeadCaptured"] =
            "a lead is a visitor with no account and no client row; no subject exists to file it under",
        ["FeedbackSubmissionCaptured"] =
            "feedback may be submitted anonymously; the email is optional contact, not a subject's record",
    };

    // Load from DISK, not from AppDomain: an assembly the test never touched is not loaded, so
    // enumerating AppDomain returns a short and arbitrary list and a guard that finds nothing PASSES.
    // The same trap the outbox guards next door call out, and the reason this class asserts it found
    // something to check.
    private static readonly Assembly[] FlowOsAssemblies = Directory
        .GetFiles(AppContext.BaseDirectory, "FlowOS.*.dll")
        .Select(TryLoad)
        .OfType<Assembly>()
        .ToArray();

    private static Assembly? TryLoad(string path)
    {
        try
        {
            return Assembly.LoadFrom(path);
        }
        catch (BadImageFormatException)
        {
            return null;
        }
    }

    private static IEnumerable<Type> DomainEventTypes() =>
        FlowOsAssemblies
            .Where(a => (a.GetName().Name ?? string.Empty).EndsWith(".Domain", StringComparison.Ordinal))
            .SelectMany(a =>
            {
                try
                {
                    return a.GetTypes();
                }
                catch (ReflectionTypeLoadException ex)
                {
                    return ex.Types.OfType<Type>().ToArray();
                }
            })
            // A domain event is a sealed reference-type record. Value objects are readonly record
            // STRUCTS by convention, which is what keeps them out of this set.
            .Where(t => t is { IsClass: true, IsSealed: true, IsAbstract: false })
            .Where(t => t.GetMethod("<Clone>$", BindingFlags.Public | BindingFlags.Instance) is not null);

    private static string[] IdentifyingProperties(Type type) =>
        type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Select(p => p.Name)
            .Where(n => DirectlyIdentifyingNames.Contains(n, StringComparer.Ordinal))
            .ToArray();

    [Fact]
    public void EveryEventCarryingDirectlyIdentifyingData_DescribesItselfOrIsListedWithAReason()
    {
        var carriers = DomainEventTypes()
            .Select(t => (Type: t, Fields: IdentifyingProperties(t)))
            .Where(x => x.Fields.Length > 0)
            .ToList();

        // The guard must be able to say no. If this ever finds nothing, the filter above stopped
        // matching events and the assertion below became vacuous — which reads exactly like success.
        Assert.NotEmpty(carriers);

        var undescribed = carriers
            .Where(x => !typeof(ICarriesPersonalData).IsAssignableFrom(x.Type))
            .Where(x => !NotDescribed.ContainsKey(x.Type.Name))
            .Select(x => $"{x.Type.FullName} carries {string.Join(", ", x.Fields)}")
            .OrderBy(x => x, StringComparer.Ordinal)
            .ToList();

        Assert.True(
            undescribed.Count == 0,
            "These event(s) carry directly identifying personal data but neither implement "
            + $"{nameof(ICarriesPersonalData)} nor appear in {nameof(NotDescribed)} with a reason "
            + "(#4618). Data held and reported in no export is the failure this guard exists for:"
            + Environment.NewLine + string.Join(Environment.NewLine, undescribed));
    }

    // An exclusion that outlives the type it excused is how an allowlist rots into a place where
    // anything can hide. If a name here no longer matches an event, it must go.
    [Fact]
    public void EveryListedException_StillNamesAnEventThatExists()
    {
        var live = DomainEventTypes().Select(t => t.Name).ToHashSet(StringComparer.Ordinal);

        var stale = NotDescribed.Keys.Where(name => !live.Contains(name)).OrderBy(n => n, StringComparer.Ordinal).ToList();

        Assert.True(
            stale.Count == 0,
            "These entries excuse an event that no longer exists — delete them: " + string.Join(", ", stale));
    }
}
