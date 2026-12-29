// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Booking;

// One thing the person does not have yet. A discipline is told by its catalogue key; a teacher and a space by their id.
public sealed record AfterBookingRow(AfterBookingRowKind Kind, string Key, Guid Id, string Name);
