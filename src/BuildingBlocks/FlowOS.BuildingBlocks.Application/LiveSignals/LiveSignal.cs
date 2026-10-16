// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Application.LiveSignals;

// A live signal carries NO DATA (ADR-0026 item 2): a kind and the id of what changed, nothing a person could be
// identified by and nothing a screen could render from. The component re-reads through the ordinary query, where
// every access check and every privacy rule is applied in one place. Adding a field here would be the first step
// toward a second read path that skips them — which is why this type has exactly two members and a test says so.
public readonly record struct LiveSignal(LiveSignalKind Kind, Guid RefId);
