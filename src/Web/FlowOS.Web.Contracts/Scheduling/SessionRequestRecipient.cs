// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Scheduling;

/// <summary>A teacher of a space a request can be sent to. The key names them within that space alone: whose account stands behind the name is not said (#14074).</summary>
public sealed record SessionRequestRecipient(Guid Key, string Name);
