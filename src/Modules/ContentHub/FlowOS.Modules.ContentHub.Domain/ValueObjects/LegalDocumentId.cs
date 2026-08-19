// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.ContentHub.Domain.ValueObjects;

public readonly record struct LegalDocumentId(Guid Value)
{
    public static LegalDocumentId New() => new(Guid.NewGuid());
}
