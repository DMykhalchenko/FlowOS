// SPDX-License-Identifier: Apache-2.0
using System.Web;

namespace FlowOS.Modules.Messenger.Infrastructure;

// Meta v2 L2 (#10243) — the dialog URL of the space's «Facebook та Instagram» connect. The only place that knows which query a Facebook
// Login for Business dialog takes, so the endpoint stays a redirect and this stays testable without a request.
public static class MetaBusinessLoginDialog
{
    // Without a configuration: business_management is what makes a Page held through a business portfolio visible (measured on prod with
    // the Graph API Explorer, #10247); pages_messaging is what the Page token needs to send (#3710).
    public const string FallbackScope = "pages_show_list,pages_messaging,business_management";

    public static string BuildUrl(MetaAppOptions options, string redirectUri, string state)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(redirectUri);
        ArgumentException.ThrowIfNullOrWhiteSpace(state);

        var query = HttpUtility.ParseQueryString(string.Empty);
        query["client_id"] = options.AppId;
        query["redirect_uri"] = redirectUri;
        query["state"] = state;
        query["response_type"] = "code";

        if (string.IsNullOrWhiteSpace(options.BusinessLoginConfigId))
        {
            query["scope"] = FallbackScope;
        }
        else
        {
            // A configuration replaces scope. A system-user token is only issued for the code flow, and Meta asks for this flag to keep it
            // (developers.facebook.com/documentation/facebook-login/facebook-login-for-business, «Business Integration System User access tokens»).
            query["config_id"] = options.BusinessLoginConfigId;
            query["override_default_response_type"] = "true";
        }

        return $"{options.DialogBaseUrl}?{query}";
    }
}
