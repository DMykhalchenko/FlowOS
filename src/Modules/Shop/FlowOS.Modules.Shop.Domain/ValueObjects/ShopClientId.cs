// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Shop.Domain.ValueObjects;

/// <summary>Cross-module mirror of the client identity.</summary>
public readonly record struct ShopClientId(Guid Value);
