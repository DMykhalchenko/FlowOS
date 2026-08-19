// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Payments.Domain.ValueObjects;

public enum PaymentProvider
{
    Monobank = 1,
    LiqPay = 2,
    // #2870 — in-person card acceptance via PrivatBank's «Термінал» app (NFC POS, app-to-app). Unlike
    // the online providers it carries a two-part secret (clid + signing key); see PrivatBankTerminalCredential.
    PrivatBankTerminal = 3,
}
