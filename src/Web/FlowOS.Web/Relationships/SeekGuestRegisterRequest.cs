// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Relationships;

// Every member is posted, empty when unused: the [FromForm] complex-type binder 400s a form that omits one (as VenuelessGuestRegisterRequest).
// The chips travel as their query spellings (SeekFormState.ToQuery) and are re-read by SeekFormState.FromQuery, which drops what it cannot vouch for.
internal sealed record SeekGuestRegisterRequest(
    string? Kind,
    string? Slug,
    string? What,
    string? Format,
    string? Days,
    string? Parts,
    string? Level,
    string? PhoneNumber,
    string? FullName,
    string? Code);
