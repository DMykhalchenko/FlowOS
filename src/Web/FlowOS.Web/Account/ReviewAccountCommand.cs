// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Identity;

namespace FlowOS.Web.Account;

/// <summary>
/// <c>FlowOS.Web.dll review-account create|revoke --email &lt;e&gt; --operator &lt;e&gt; --reason &lt;text&gt;</c> — the platform
/// admin's way to make and end a review account (DEC-401, #10222). Run inside the image by the flowos-ops script
/// (flowos-ops#2735); the host is built, this runs, and the process exits before anything listens, so there is no
/// route to attack.
/// </summary>
/// <remarks>
/// The password of a new account is read from the FIRST LINE OF STANDARD INPUT, never from an argument: an argument
/// lands in the shell history and in <c>ps</c>. Nothing here prints it, and nothing it calls may (the command record
/// redacts it). The operator is named by email and must hold PlatformOwner or PlatformAdmin, so the audit entry
/// records who acted rather than a shell.
/// </remarks>
public static class ReviewAccountCommand
{
    public const string Verb = "review-account";

    public static bool Handles(string[] args) => args.Length > 0 && args[0] == Verb;

    public static async Task<int> RunAsync(
        IServiceProvider services, string[] args, TextReader input, TextWriter output, TextWriter error, CancellationToken cancellationToken = default)
    {
        var action = args.Length > 1 ? args[1] : null;
        var email = Option(args, "--email");
        var operatorEmail = Option(args, "--operator");
        var reason = Option(args, "--reason");

        if (action is not ("create" or "revoke") || email is null || operatorEmail is null || reason is null)
        {
            await error.WriteLineAsync("usage: review-account create|revoke --email <e> --operator <e> --reason <text>   (create reads the password from the first line of stdin)");
            return 2;
        }

        try
        {
            await using var scope = services.CreateAsyncScope();
            var store = scope.ServiceProvider.GetRequiredService<IReviewAccountStore>();
            var handler = scope.ServiceProvider.GetRequiredService<ReviewAccountHandler>();

            var operatorId = await store.FindPlatformOperatorIdAsync(operatorEmail.Trim(), cancellationToken)
                ?? throw new InvalidOperationException("user.review_account_operator_not_platform_admin");
            var context = new OperatorContext(PlatformActorId.From(operatorId), $"review-account-{Guid.NewGuid():N}");

            if (action == "create")
            {
                var firstLine = await input.ReadLineAsync(cancellationToken);
                var created = await handler.CreateAsync(new CreateReviewAccountCommand(context, email, reason, firstLine ?? string.Empty), cancellationToken);
                await output.WriteLineAsync($"created review account {created.AccountId}, signs in with {email.Trim()}, exempt from the phone gate until {created.ExpiresAt:O}");
                await output.WriteLineAsync("the exemption is in force only while Release.Account.ReviewAccount is on for this stand.");
            }
            else
            {
                await handler.RevokeAsync(new RevokeReviewAccountCommand(context, email, reason), cancellationToken);
                await output.WriteLineAsync($"revoked the review account {email.Trim()}");
            }

            return 0;
        }
        catch (InvalidOperationException ex)
        {
            await error.WriteLineAsync($"error: {ex.Message}");
            return 1;
        }
    }

    private static string? Option(string[] args, string name)
    {
        var i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }
}
