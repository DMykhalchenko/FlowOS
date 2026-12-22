// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FlowOS.Web.FirstParty;

// The one JSON shape of the data the first-party API sends and the shell reads: the contract records themselves, camelCase, enums by name. Both sides use this, so a record
// that gains a member reaches the shell without a second mapping to forget.
public static class FirstPartyJson
{
    public static JsonSerializerOptions Options { get; } = Create();

    private static JsonSerializerOptions Create()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        options.Converters.Add(new JsonStringEnumConverter());
        options.MakeReadOnly(populateMissingResolver: true);
        return options;
    }
}
