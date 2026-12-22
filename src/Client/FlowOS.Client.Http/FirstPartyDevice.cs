// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.ClientHttp;

// The device the person signs in on: an id the shell makes once and keeps, and a name the person can read under «My devices».
public sealed record FirstPartyDevice(string Id, string Label);
