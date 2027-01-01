// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Relationships;

/// <summary>What the «Запит надіслано» card states back (board SeekFormSent): the request as stored, and the day it lapses.</summary>
public sealed record SeekRequestSent(SeekRequestDraft Request, DateTimeOffset ExpiresAtUtc);
