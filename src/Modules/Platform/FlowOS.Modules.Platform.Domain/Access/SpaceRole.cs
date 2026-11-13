// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Access;

/// <summary>
/// What a person is to a space (DEC-257). Persisted as a string, so the order is free; the names are the stored values.
/// </summary>
public enum SpaceRole
{
    /// <summary>Everything, including the tariff and the invoices, the payment providers and deleting the space. One per space.</summary>
    Owner,

    /// <summary>Everything except those three.</summary>
    Administrator,
}
