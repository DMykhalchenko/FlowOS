// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.ContentHub.Domain.ValueObjects;

public readonly record struct EmbedPayload
{
    public const int UrlMaxLength = 2_000;

    public string Url { get; }
    public string? Caption { get; }

    public EmbedPayload(string url, string? caption)
    {
        if (string.IsNullOrWhiteSpace(url))
            throw new InvalidOperationException("content.block.embed_url_required");
        if (url.Length > UrlMaxLength)
            throw new InvalidOperationException("content.block.url_too_long");
        Url = url;
        Caption = caption;
    }
}
