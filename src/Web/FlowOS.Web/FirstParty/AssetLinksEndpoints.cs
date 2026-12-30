// SPDX-License-Identifier: Apache-2.0
using Microsoft.Extensions.Options;

namespace FlowOS.Web.FirstParty;

// ADR-0032 / #13812: the file Android reads to let the shell open this host's links, the sign-in's answer among them, without asking the person which app to use.
public static class AssetLinksEndpoints
{
    public const string Path = "/.well-known/assetlinks.json";

    public static void MapAssetLinks(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapGet(Path, Handle).AllowAnonymous();

    internal static IResult Handle(IOptions<AndroidAppLinkOptions> options)
    {
        var statements = options.Value.AndroidApps
            .Where(app => !string.IsNullOrWhiteSpace(app.PackageName) && app.CertificateFingerprints.Count > 0)
            .Select(app => new Dictionary<string, object>
            {
                ["relation"] = new[] { "delegate_permission/common.handle_all_urls" },
                ["target"] = new Dictionary<string, object>
                {
                    ["namespace"] = "android_app",
                    ["package_name"] = app.PackageName,
                    ["sha256_cert_fingerprints"] = app.CertificateFingerprints,
                },
            })
            .ToList();

        return statements.Count == 0 ? Results.NotFound() : Results.Json(statements);
    }
}
