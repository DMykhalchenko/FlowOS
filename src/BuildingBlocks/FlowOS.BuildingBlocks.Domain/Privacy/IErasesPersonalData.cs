// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Domain.Privacy;

/// <summary>A domain event that says a subject's personal data must be removed, not recorded.</summary>
/// <remarks>
/// <para>The symmetric half of <see cref="ICarriesPersonalData"/>, and the reason it has to exist:
/// the projection is a SECOND copy of personal data, so an aggregate scrubbing its own fields does not
/// reach it. <c>Client.Erase()</c> sets the name and email to placeholders and raises its event; without
/// this contract the projection would keep the original values forever — a right-to-erasure defect
/// created by the mechanism built for right-of-access.</para>
///
/// <para>Deliberately NOT expressed as describing oneself. Describing ADDS a record; this removes
/// several, and an interface whose one method is called <c>Describe</c> cannot honestly mean both.</para>
/// </remarks>
public interface IErasesPersonalData
{
    PersonalDataSubject ErasedSubject { get; }
}
