// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Offline;

// The saved schedule in words, as offline.js makes it for the offline page of the site and for the app.
public sealed record SavedSchedule(string Title, string When, string Note, IReadOnlyList<SavedScheduleDay> Groups);
