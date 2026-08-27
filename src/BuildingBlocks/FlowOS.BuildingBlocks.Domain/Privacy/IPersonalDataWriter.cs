// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Domain.Privacy;

/// <summary>The sink an event describes itself into, so that the projection never learns its type.</summary>
/// <remarks>
/// Half of the double dispatch (#4618, ruling on #4539). The drain does
/// <c>if (evt is ICarriesPersonalData p) p.Describe(writer)</c> and nothing else, so no module's event
/// shape is known outside that module, and the obligation to describe a new event sits on the event
/// itself rather than in a registration somewhere the author will never open.
/// </remarks>
public interface IPersonalDataWriter
{
    /// <summary>Begin a record about one person, in one named section of their export.</summary>
    /// <param name="section">
    /// Dot-namespaced, the same idiom as the domain error keys — <c>crm.client</c>, <c>booking.booking</c>.
    /// It names the section the data lands in, so an export reads as a document rather than a heap.
    /// </param>
    IPersonalDataRecord About(PersonalDataSubject subject, string section);
}

/// <summary>One record being described, field by field.</summary>
public interface IPersonalDataRecord
{
    IPersonalDataRecord Field(string name, string? value);

    /// <summary>
    /// A timestamp, rendered by the sink rather than by the caller.
    /// </summary>
    /// <remarks>
    /// Deliberately not left to each event to format. Sixteen modules formatting their own dates is
    /// sixteen chances for an export to carry three date formats, and the person receiving it cannot
    /// ask which one a given column is in.
    /// </remarks>
    IPersonalDataRecord Field(string name, DateTimeOffset value);
}
