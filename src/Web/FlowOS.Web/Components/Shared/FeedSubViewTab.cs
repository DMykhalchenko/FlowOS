// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components.Shared;

// One segment of a cell's sub-view axis on the plate (component-canon §6a-subview): its ?view= id and its
// localized label.
public sealed record FeedSubViewTab(string Id, string Label);
