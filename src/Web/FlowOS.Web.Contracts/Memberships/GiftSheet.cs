// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Memberships;

/// <summary><see cref="Gift"/> is null exactly when <see cref="View"/> is <see cref="GiftView.Unknown"/> or <see cref="GiftView.TooMany"/>.</summary>
public sealed record GiftSheet(GiftView View, GiftDetails? Gift)
{
    public static GiftSheet Unknown { get; } = new(GiftView.Unknown, null);

    public static GiftSheet TooMany { get; } = new(GiftView.TooMany, null);
}
