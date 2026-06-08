using System.Security.Claims;
using System.Text;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Domain.Tenants;
using Microsoft.AspNetCore.Identity;

namespace FlowOS.Web.Account;

public static class AccountEndpoints
{
    private const string AuthenticatedHome = "/dashboard";

    // Mirrors FlowOS.Web.Components.FlowClaimTypes; surfaced in the workspace header.
    internal const string StudioNameClaimType = "studio_name";

    public static WebApplication MapAccountEndpoints(this WebApplication app)
    {
        app.MapPost("/account/login", HandleLogin)
           .AllowAnonymous()
           .DisableAntiforgery();

        app.MapPost("/account/logout", HandleLogout)
           .RequireAuthorization();

        app.MapPost("/account/create-studio", HandleCreateStudio)
           .RequireAuthorization()
           .DisableAntiforgery();

        app.MapPost("/account/register", HandleRegister)
           .AllowAnonymous()
           .DisableAntiforgery();

        app.MapPost("/account/forgot-password", HandleForgotPassword)
           .AllowAnonymous()
           .DisableAntiforgery();

        app.MapPost("/account/reset-password", HandleResetPassword)
           .AllowAnonymous()
           .DisableAntiforgery();

        app.MapGet("/account/verify-email", HandleVerifyEmail)
           .AllowAnonymous();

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
        RoleManager<FlowOSRole> roleManager,
        SignInManager<FlowOSUser> signInManager,
        ITenantRepository tenantRepository,
        [Microsoft.AspNetCore.Mvc.FromForm] RegisterRequest request,
        CancellationToken cancellationToken)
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

        // Self-registration provisions a new studio: the registrant owns a tenant and
        // holds the StudioOwner role, so the workspace they land on is fully accessible.
        await ProvisionStudioForUserAsync(
            user, request.FullName!, request.Email!, userManager, roleManager, tenantRepository, cancellationToken);

        await signInManager.SignInAsync(user, isPersistent: false);
        return Results.Redirect(AuthenticatedHome);
    }

    private static async Task<IResult> HandleCreateStudio(
        HttpContext ctx,
        UserManager<FlowOSUser> userManager,
        RoleManager<FlowOSRole> roleManager,
        SignInManager<FlowOSUser> signInManager,
        ITenantRepository tenantRepository,
        CancellationToken cancellationToken)
    {
        var user = await userManager.GetUserAsync(ctx.User);
        if (user is null)
            return Results.Redirect("/account/sign-in");

        // Already owns a studio — nothing to provision.
        if (user.TenantId is not null)
            return Results.Redirect(AuthenticatedHome);

        var email = user.Email ?? user.UserName ?? string.Empty;
        var displayName = email.Contains('@') ? email[..email.IndexOf('@')] : email;

        await ProvisionStudioForUserAsync(
            user, displayName, email, userManager, roleManager, tenantRepository, cancellationToken);

        // Reissue the auth cookie so the new tenant and role claims take effect immediately.
        await signInManager.RefreshSignInAsync(user);
        return Results.Redirect(AuthenticatedHome);
    }

    // Single provisioning path shared by registration and create-studio: assigns a new
    // tenant to the user, creates the tenant, grants the StudioOwner role, and records the
    // studio_name claim surfaced in the workspace header.
    private static async Task ProvisionStudioForUserAsync(
        FlowOSUser user,
        string displayName,
        string email,
        UserManager<FlowOSUser> userManager,
        RoleManager<FlowOSRole> roleManager,
        ITenantRepository tenantRepository,
        CancellationToken cancellationToken)
    {
        var tenantId = TenantId.New();
        user.AssignTenant(tenantId);
        await userManager.UpdateAsync(user);

        var studioName = BuildStudioName(displayName);
        var slug = await ReserveStudioSlugAsync(tenantRepository, displayName, email, cancellationToken);
        await tenantRepository.AddAsync(Tenant.Create(tenantId, studioName, slug), cancellationToken);
        await tenantRepository.SaveChangesAsync(cancellationToken);

        if (!await roleManager.RoleExistsAsync(FlowOSRoles.StudioOwner))
            await roleManager.CreateAsync(new FlowOSRole(FlowOSRoles.StudioOwner));

        await userManager.AddToRoleAsync(user, FlowOSRoles.StudioOwner);
        await userManager.AddClaimAsync(user, new Claim(StudioNameClaimType, studioName));
    }

    internal static string BuildStudioName(string fullName)
    {
        var trimmed = fullName.Trim();
        return trimmed.Length == 0 ? "My Studio" : $"{trimmed}'s Studio";
    }

    internal static string BuildStudioSlug(string fullName, string email)
    {
        var source = Slugify(fullName);
        if (source.Length == 0)
            source = Slugify(email.Contains('@') ? email[..email.IndexOf('@')] : email);

        return source.Length == 0 ? "studio" : source;
    }

    private static async Task<string> ReserveStudioSlugAsync(
        ITenantRepository tenantRepository,
        string fullName,
        string email,
        CancellationToken cancellationToken)
    {
        var baseSlug = BuildStudioSlug(fullName, email);
        var candidate = baseSlug;
        var suffix = 1;

        while (await tenantRepository.FindBySlugAsync(candidate, cancellationToken) is not null)
        {
            suffix++;
            candidate = $"{baseSlug}-{suffix}";
        }

        return candidate;
    }

    private static string Slugify(string value)
    {
        var builder = new StringBuilder(value.Length);
        var lastWasHyphen = false;

        foreach (var ch in value.Trim().ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(ch))
            {
                builder.Append(ch);
                lastWasHyphen = false;
            }
            else if (!lastWasHyphen && builder.Length > 0)
            {
                builder.Append('-');
                lastWasHyphen = true;
            }
        }

        return builder.ToString().Trim('-');
    }

    private static async Task<IResult> HandleForgotPassword(
        UserManager<FlowOSUser> userManager,
        IPasswordResetMailer mailer,
        [Microsoft.AspNetCore.Mvc.FromForm] ForgotPasswordRequest request)
    {
        if (!string.IsNullOrWhiteSpace(request.Email))
        {
            var user = await userManager.FindByEmailAsync(request.Email.Trim());
            if (user is not null)
            {
                var token = await userManager.GeneratePasswordResetTokenAsync(user);
                await mailer.SendAsync(user.Email!, token);
            }
        }

        // Always redirect to the same "sent" state to avoid user enumeration.
        return Results.Redirect("/account/forgot-password?sent=true");
    }

    private static async Task<IResult> HandleResetPassword(
        UserManager<FlowOSUser> userManager,
        [Microsoft.AspNetCore.Mvc.FromForm] ResetPasswordRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Email) ||
            string.IsNullOrWhiteSpace(request.Token) ||
            string.IsNullOrWhiteSpace(request.Password) ||
            string.IsNullOrWhiteSpace(request.ConfirmPassword))
            return Results.Redirect("/account/reset-password?error=missing");

        if (request.Password != request.ConfirmPassword)
            return Results.Redirect(
                $"/account/reset-password?email={Uri.EscapeDataString(request.Email)}&token={Uri.EscapeDataString(request.Token)}&error=mismatch");

        var user = await userManager.FindByEmailAsync(request.Email.Trim());
        if (user is null)
            return Results.Redirect("/account/reset-password?error=failed");

        var result = await userManager.ResetPasswordAsync(user, request.Token, request.Password);
        if (!result.Succeeded)
            return Results.Redirect(
                $"/account/reset-password?email={Uri.EscapeDataString(request.Email)}&token={Uri.EscapeDataString(request.Token)}&error=failed");

        return Results.Redirect("/account/reset-password?done=true");
    }

    private static async Task<IResult> HandleVerifyEmail(
        UserManager<FlowOSUser> userManager,
        string? userId,
        string? token)
    {
        if (string.IsNullOrWhiteSpace(userId) || string.IsNullOrWhiteSpace(token))
            return Results.Redirect("/account/verify-email?failed=true");

        var user = await userManager.FindByIdAsync(userId);
        if (user is null)
            return Results.Redirect("/account/verify-email?failed=true");

        var result = await userManager.ConfirmEmailAsync(user, token);
        return result.Succeeded
            ? Results.Redirect("/account/verify-email?success=true")
            : Results.Redirect("/account/verify-email?failed=true");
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

    internal static string SanitizeReturnUrl(string? returnUrl)
    {
        if (string.IsNullOrWhiteSpace(returnUrl)) return AuthenticatedHome;
        if (!returnUrl.StartsWith('/')) return AuthenticatedHome;

        // Reject protocol-relative ("//host") and backslash ("/\host") forms: both
        // start with '/' but browsers resolve them off-site, which would be an open redirect.
        if (returnUrl.StartsWith("//", StringComparison.Ordinal) ||
            returnUrl.StartsWith("/\\", StringComparison.Ordinal))
            return AuthenticatedHome;

        if (!Uri.IsWellFormedUriString(returnUrl, UriKind.Relative)) return AuthenticatedHome;
        return returnUrl;
    }
}

internal sealed record LoginRequest(string? Email, string? Password, string? ReturnUrl);
internal sealed record RegisterRequest(string? FullName, string? Email, string? Password, string? ConfirmPassword);
internal sealed record ForgotPasswordRequest(string? Email);
internal sealed record ResetPasswordRequest(string? Email, string? Token, string? Password, string? ConfirmPassword);
