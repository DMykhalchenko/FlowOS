// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.DeveloperPlatform.Infrastructure.Webhooks;

// The master keys, base64, at least 256 bits, by key id. They live in the host secrets only (ADR-0028 §6).
public sealed class WebhookSigningOptions
{
    public const string SectionName = "DeveloperPlatform:Webhooks";

    public string? ActiveKeyId { get; set; }

    public Dictionary<string, string> Keys { get; set; } = [];
}
