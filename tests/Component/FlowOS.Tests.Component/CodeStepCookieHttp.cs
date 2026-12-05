using FlowOS.Web.Account;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

/// #11917 — a request that carries the sealed «number the code went to» cookie of one door, built through the
/// real <see cref="CodeStepPhoneCookie.Store"/> so a test cannot seal it under a purpose the page does not read.
internal static class CodeStepCookieHttp
{
    public static HttpContext For(IServiceProvider services, string door, string? phone)
    {
        var request = new DefaultHttpContext { RequestServices = services };
        if (phone is null)
            return request;

        var dataProtection = services.GetRequiredService<IDataProtectionProvider>();
        var response = new DefaultHttpContext { RequestServices = services };
        CodeStepPhoneCookie.Store(response, dataProtection, door, phone);

        var setCookie = response.Response.Headers.SetCookie.ToString();
        request.Request.Headers.Cookie = setCookie[..setCookie.IndexOf(';', StringComparison.Ordinal)];
        return request;
    }

    /// DEC-432 ruling B — the same, for the address a letter code went to (<see cref="CodeStepEmailCookie"/>).
    public static HttpContext ForLetter(IServiceProvider services, string email, DateTimeOffset sentAt)
    {
        var request = new DefaultHttpContext { RequestServices = services };
        var response = new DefaultHttpContext { RequestServices = services };
        CodeStepEmailCookie.Store(response, services.GetRequiredService<IDataProtectionProvider>(), email, sentAt);

        var setCookie = response.Response.Headers.SetCookie.ToString();
        request.Request.Headers.Cookie = setCookie[..setCookie.IndexOf(';', StringComparison.Ordinal)];
        return request;
    }
}
