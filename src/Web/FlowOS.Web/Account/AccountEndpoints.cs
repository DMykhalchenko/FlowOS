using FlowOS.Modules.Platform.Domain.Identity;
using Microsoft.AspNetCore.Identity;

namespace FlowOS.Web.Account;

public static class AccountEndpoints
{
    public static WebApplication MapAccountEndpoints(this WebApplication app)
    {
        app.MapPost("/account/login", HandleLogin)
           .AllowAnonymous()
           .DisableAntiforgery();

        app.MapPost("/account/logout", HandleLogout)
           .RequireAuthorization();

        app.MapPost("/account/register", HandleRegister)
           .AllowAnonymous()
           .DisableAntiforgery();

        return app;
    }

    private static async Task<IResult> HandleLogin(
        HttpContext ctx,
        SignInManager<FlowOSUser> signInManager,
        [Microsoft.AspNetCore.Mvc.FromForm] LoginRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrWhiteSpace(request.Password))
            return Results.Redirect(BuildSignInUrl(request.ReturnUrl, "missing"));

        var result = await signInManager.PasswordSignInAsync(
            request.Email.Trim(),
            request.Password,
            isPersistent: false,
            lockoutOnFailure: true);

        if (result.Succeeded)
        {
            var returnUrl = SanitizeReturnUrl(request.ReturnUrl);
            return Results.Redirect(returnUrl);
        }

        var error = result.IsLockedOut ? "locked" : "invalid";
        return Results.Redirect(BuildSignInUrl(request.ReturnUrl, error));
    }

    private static async Task<IResult> HandleRegister(
        UserManager<FlowOSUser> userManager,
        SignInManager<FlowOSUser> signInManager,
        [Microsoft.AspNetCore.Mvc.FromForm] RegisterRequest request)
    {
        var errors = new List<string>();

        if (string.IsNullOrWhiteSpace(request.FullName) ||
            string.IsNullOrWhiteSpace(request.Email) ||
            string.IsNullOrWhiteSpace(request.Password) ||
            string.IsNullOrWhiteSpace(request.ConfirmPassword))
        {
            errors.Add("All fields are required.");
            return Results.Redirect($"/account/register?error={Uri.EscapeDataString(string.Join("|", errors))}");
        }

        if (request.Password != request.ConfirmPassword)
        {
            errors.Add("Passwords do not match.");
            return Results.Redirect($"/account/register?error={Uri.EscapeDataString(string.Join("|", errors))}");
        }

        var user = FlowOSUser.CreatePlatformUser(request.Email.Trim());
        var result = await userManager.CreateAsync(user, request.Password);

        if (!result.Succeeded)
        {
            errors.AddRange(result.Errors.Select(e => e.Description));
            return Results.Redirect($"/account/register?error={Uri.EscapeDataString(string.Join("|", errors))}");
        }

        await signInManager.SignInAsync(user, isPersistent: false);
        return Results.Redirect("/admin/schedule");
    }

    private static async Task<IResult> HandleLogout(
        SignInManager<FlowOSUser> signInManager)
    {
        await signInManager.SignOutAsync();
        return Results.Redirect("/account/sign-in");
    }

    private static string BuildSignInUrl(string? returnUrl, string error)
    {
        var url = $"/account/sign-in?error={error}";
        if (!string.IsNullOrWhiteSpace(returnUrl))
            url += $"&returnUrl={Uri.EscapeDataString(returnUrl)}";
        return url;
    }

    private static string SanitizeReturnUrl(string? returnUrl)
    {
        if (string.IsNullOrWhiteSpace(returnUrl)) return "/admin/schedule";
        if (!Uri.IsWellFormedUriString(returnUrl, UriKind.Relative)) return "/admin/schedule";
        if (!returnUrl.StartsWith('/')) return "/admin/schedule";
        return returnUrl;
    }
}

internal sealed record LoginRequest(string? Email, string? Password, string? ReturnUrl);
internal sealed record RegisterRequest(string? FullName, string? Email, string? Password, string? ConfirmPassword);
