// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Integrations.Application.GoogleBusinessProfile;

// #10258 (G4) — what FlowOS reads from, and writes to, a space's Google Business Profile. A profile is a Google "location";
// the account that owns it is looked up by the client. Only the fields the space page keeps are read.
public sealed record GoogleBusinessLocation(string Name, string Title, string? StreetAddress, string? Locality, string? Telephone);

public interface IGoogleBusinessProfileClient
{
    // The first location the connected account manages, or null when it manages none.
    Task<GoogleBusinessLocation?> GetFirstLocationAsync(string accessToken, CancellationToken cancellationToken);

    // Points the profile's booking (appointment) link at `uri` — Place Actions. `locationName` is the resource name `locations/{id}`.
    Task SetBookingLinkAsync(string accessToken, string locationName, Uri uri, CancellationToken cancellationToken);
}
