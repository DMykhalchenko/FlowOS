// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Offline;

public sealed record SavedScheduleDay(string Label, string Date, IReadOnlyList<SavedScheduleRow> Rows);
