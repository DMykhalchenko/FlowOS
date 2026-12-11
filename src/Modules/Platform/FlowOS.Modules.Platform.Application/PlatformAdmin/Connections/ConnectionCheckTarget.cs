// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Application.PlatformAdmin.Connections;

/// <summary>
/// The outside services «Перевірити зʼєднання» can ask (DEC-321, #7585 layer 4; owner 2026-12-11): monobank by the platform billing key,
/// the SMS provider by its balance, the platform Telegram bot by its webhook. LiqPay, Google and Facebook have no call to ask, so no button.
/// </summary>
public enum ConnectionCheckTarget
{
    Monobank,
    Sms,
    Telegram,
}
