// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.Modules.Conversations.Application.Commands;
using FlowOS.Modules.Conversations.Domain.ValueObjects;
using FlowOS.Web.Localization;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;

namespace FlowOS.Web.Conversations;

/// <summary>
/// D52-X60 / D52-X60a (#12102) — queues the founder's welcome in a person's «Підтримка FlowOS»: the student text when an account is made, the teaching text when the
/// role of a teacher or a space appears. Called by the door that made the account or the role, never by an outbox consumer: the text is in the person's interface
/// language AT THAT MOMENT (owner, 03.12), and only the request knows it — no account carries a language (#1015). A caller that is not the person's own request
/// (a teacher adding a client by phone) passes no culture, and the text is Ukrainian.
/// </summary>
/// <remarks>
/// The post runs on <see cref="IDeferredWork"/>, after the response: a sign-up door answers in the same time whether or not it made an account (#5249), and a welcome
/// must not be the thing that tells them apart. The limit that buys: a welcome still queued when the host stops is lost — the person has an unread message less, nothing
/// else. Once per thread and kind is <see cref="PostWelcomeHandler"/>'s (a unique index), so a person who already has the teaching welcome from <c>/activate</c> does not
/// get it again when they make a space.
/// </remarks>
public sealed class FounderWelcome(
    IReleaseFlagGate flags,
    IOptions<FounderWelcomeOptions> options,
    IDeferredWork work,
    ILogger<FounderWelcome> logger)
{
    public const string StudentKey = "Conversations.FounderWelcome.Student";
    public const string TeachingKey = "Conversations.FounderWelcome.Teaching";

    /// <summary>The student welcome for an account just made. <paramref name="personsOwnRequest"/> false — someone else made it (a teacher by phone, the Telegram bot) — renders it in Ukrainian.</summary>
    public void QueueStudent(PlatformActorId person, bool personsOwnRequest) =>
        Queue(person, WelcomeKind.Student, personsOwnRequest ? CultureInfo.CurrentUICulture.Name : null);

    /// <summary>The teaching welcome when a teacher's or a space's role has just appeared, in this request's language — always the person's own.</summary>
    public void QueueTeaching(PlatformActorId person) =>
        Queue(person, WelcomeKind.Teaching, CultureInfo.CurrentUICulture.Name);

    /// <summary>Queues the welcome of <paramref name="kind"/> for <paramref name="person"/>, rendered in <paramref name="culture"/> (the product default when null).</summary>
    internal void Queue(PlatformActorId person, WelcomeKind kind, string? culture)
    {
        if (!flags.IsEnabled(ReleaseFlags.ConversationsFounderWelcome) || !options.Value.IsConfigured)
            return;

        var founder = PlatformActorId.From(options.Value.AccountId!.Value);
        if (founder == person)
            return;

        work.Enqueue("conversations.founder_welcome", async (services, ct) =>
        {
            string text;
            using (NotificationCulture.Render(culture))
                text = services.GetRequiredService<IStringLocalizer<SharedResource>>()[KeyOf(kind)];

            var outcome = await services.GetRequiredService<PostWelcomeHandler>()
                .HandleAsync(new PostWelcomeCommand(person, founder, kind, text), ct)
                .ConfigureAwait(false);
            logger.LogInformation("Founder's {Kind} welcome for a new account: {Outcome}", kind, outcome);
        });
    }

    internal static string KeyOf(WelcomeKind kind) => kind switch
    {
        WelcomeKind.Student => StudentKey,
        WelcomeKind.Teaching => TeachingKey,
        _ => throw new InvalidOperationException("conversations.welcome_kind_unknown"),
    };
}
