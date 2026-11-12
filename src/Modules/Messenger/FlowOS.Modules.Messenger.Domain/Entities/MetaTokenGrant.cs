// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Messenger.Domain.Entities;

// Meta v2 L2 (#10243, meta-integration-v2.md §3.4) — whose authority a connection's Page token was derived from. A Page token derived from a
// person's user token stops working when that person loses their role or leaves; one derived from a business system-user token (Facebook
// Login for Business with a configuration) belongs to the space's business portfolio and survives the admin who clicked. Persisted as a
// string, so the order below carries no meaning.
public enum MetaTokenGrant
{
    User,
    BusinessSystemUser,
}
