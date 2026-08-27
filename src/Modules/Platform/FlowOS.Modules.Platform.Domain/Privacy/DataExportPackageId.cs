// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Privacy;

public readonly record struct DataExportPackageId(Guid Value)
{
    public static DataExportPackageId New() => new(Guid.NewGuid());
}
