// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Geo;

namespace FlowOS.Web.Wallet;

// What is printed on the Wallet pass of a booked class (#10876, D26-K7/K11). No client name, price or payment status: a lock screen is read by
// whoever holds the phone. WhatToBring belongs to the back of the pass only. ImageRef is a media ref; a platform slice makes the absolute URL.
public sealed record WalletPassContent(
    string OrganiserName,
    string? ImageRef,
    string Title,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    bool IsOnline,
    string? PlaceLine,
    GeoCoordinates? Coordinates,
    string? LeaderName,
    string? WhatToBring,
    bool IsCancelled);
