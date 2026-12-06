// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Shop.Application.Quotas;

// A studio's products on sale against its limit (DEC-433). `Limit` null is a studio with no limit (Pro); then nothing was counted and `Used` is 0.
public readonly record struct ShopProductQuotaReading(int? Limit, int Used)
{
    public bool IsReached => Limit is { } max && Used >= max;
}
