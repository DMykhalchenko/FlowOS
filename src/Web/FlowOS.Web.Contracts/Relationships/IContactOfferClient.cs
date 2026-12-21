// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Presentation;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Relationships;

// The sheet «Викладачі не бачать ваших контактів» (DEC-422 item 7, D52-V4, D52-X7b; board ContactOpenOnce): the teachers who WOULD see the contact, the person's phone read back masked, and whether they have an e-mail — the two switches
// the board draws. Pending is false for a person who was never offered or has answered already, and the sheet then says the offer is gone.
public sealed record ContactOfferView(bool Pending, IReadOnlyList<string> TeacherNames, string? MaskedPhone, bool HasEmail);

public interface IContactOfferClient
{
    Task<ContactOfferView> GetViewAsync(PlatformActorId person, CancellationToken cancellationToken);

    Task ShowAsync(PlatformActorId person, bool phone, bool email, CancellationToken cancellationToken);

    Task DeclineAsync(PlatformActorId person, CancellationToken cancellationToken);
}
