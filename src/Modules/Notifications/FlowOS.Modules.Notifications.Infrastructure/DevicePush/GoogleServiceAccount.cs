// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FlowOS.Modules.Notifications.Infrastructure.DevicePush;

// The two members of a Google service-account file this gateway needs. Not a record, for the reason on FcmOptions. The file's own `token_uri` is deliberately NOT read:
// the token endpoint is a constant, so a file cannot point the host's credentials at another address.
internal sealed class GoogleServiceAccount
{
    [JsonPropertyName("client_email")]
    public string? ClientEmail { get; set; }

    [JsonPropertyName("private_key")]
    public string? PrivateKey { get; set; }

    public bool IsComplete => !string.IsNullOrWhiteSpace(ClientEmail) && !string.IsNullOrWhiteSpace(PrivateKey);

    public static GoogleServiceAccount? TryParse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return null;

        try
        {
            var account = JsonSerializer.Deserialize<GoogleServiceAccount>(json);
            return account is { IsComplete: true } ? account : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public override string ToString() => nameof(GoogleServiceAccount);
}
