// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.ContentHub.Domain.ValueObjects;

public readonly record struct EmbedPayload
{
    public const int UrlMaxLength = 2_000;

    public string Url { get; }
    public string? Caption { get; }

    private EmbedPayload(string url, string? caption)
    {
        Url = url;
        Caption = caption;
    }

    /// <summary>A video of one of the hosts a page may show in itself, by the address a person copies.</summary>
    public static EmbedPayload Video(string url, string? caption)
    {
        if (string.IsNullOrWhiteSpace(url))
            throw new InvalidOperationException("content.block.embed_url_required");
        if (url.Length > UrlMaxLength)
            throw new InvalidOperationException("content.block.url_too_long");
        if (VideoAddress.PlayerOf(url) is null)
            throw new InvalidOperationException("content.block.embed_host_unsupported");

        return new EmbedPayload(url, caption);
    }

    /// <summary>A block loaded from storage: one written before the hosts were named (#14085) is still read, and shown as a link.</summary>
    internal static EmbedPayload Reconstitute(string url, string? caption) => new(url, caption);
}
