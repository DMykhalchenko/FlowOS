// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.ContentHub.Domain.ValueObjects;

public readonly record struct CtaPayload
{
    public const int LabelMaxLength = 200;
    public const int UrlMaxLength = 2_000;

    public string Label { get; }
    public string Url { get; }

    public CtaPayload(string label, string url)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(label);
        ArgumentException.ThrowIfNullOrWhiteSpace(url);
        if (label.Length > LabelMaxLength)
            throw new InvalidOperationException("content.block.cta_label_too_long");
        if (url.Length > UrlMaxLength)
            throw new InvalidOperationException("content.block.url_too_long");
        Label = label;
        Url = url;
    }
}
