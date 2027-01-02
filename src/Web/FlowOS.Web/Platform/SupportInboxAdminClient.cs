// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Conversations.Application;
using FlowOS.Modules.Conversations.Application.Queries;
using FlowOS.Modules.Conversations.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Application.Feedback;
using FlowOS.Modules.Platform.Application.PlatformAdmin;

namespace FlowOS.Web.Platform;

// Each operation resolves its handlers from a fresh DI child scope rather than constructor-injecting them, so an overlapping read never shares (and races on) the one
// circuit-scoped DbContext (#2453, ADR-0014).
public sealed class SupportInboxAdminClient : ISupportInboxAdminClient
{
    private const string ErrorAuditFailed = "operator.audit_failed";
    private const string ErrorFailed = "operator.support_failed";

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<SupportInboxAdminClient> _logger;

    public SupportInboxAdminClient(IServiceScopeFactory scopeFactory, ILogger<SupportInboxAdminClient> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    public async Task<SupportInbox> GetInboxAsync(SupportInboxFilter filter, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var page = await sp.GetRequiredService<SupportInboxHandler>().HandleAsync(new SupportInboxQuery(filter), cancellationToken).ConfigureAwait(false);
        var names = new NameBook(sp, cancellationToken);

        var items = new List<SupportInboxItem>(page.Rows.Count);
        foreach (var row in page.Rows)
        {
            items.Add(new SupportInboxItem(
                row.Id.Value, await names.CounterpartAsync(row.CounterpartKind, row.CounterpartId).ConfigureAwait(false),
                row.State, row.LastText, row.LastAt, row.LastFromPlatform, row.TaskNumber, row.LastIsReport, row.ReportedText));
        }

        var legacy = await sp.GetRequiredService<CountOpenFeedbackSubmissionsQueryHandler>()
            .HandleAsync(new CountOpenFeedbackSubmissionsQuery(), cancellationToken).ConfigureAwait(false);
        return new SupportInbox(items, page.NewCount, page.WaitingCount, legacy);
    }

    public async Task<SupportThreadDetail?> GetThreadAsync(Guid conversationId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        SupportThreadView view;
        try
        {
            view = await sp.GetRequiredService<SupportThreadHandler>()
                .HandleAsync(new SupportThreadQuery(new ConversationId(conversationId)), cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException ex) when (ex.Message == DomainErrorCodes.Conversations.NotAParticipant)
        {
            return null;
        }

        var names = new NameBook(sp, cancellationToken);
        var lines = new List<SupportThreadLine>(view.Messages.Count);
        foreach (var message in view.Messages)
        {
            var fromPlatform = message.OnBehalfOf.IsPlatform;
            var author = fromPlatform
                ? await names.OperatorAsync(message.Author).ConfigureAwait(false)
                : await names.PersonAsync(message.Author.Value).ConfigureAwait(false);
            lines.Add(new SupportThreadLine(message.SentAt, fromPlatform, author, message.IsRedacted ? string.Empty : message.Text));
        }

        var report = await sp.GetRequiredService<GetFeedbackForSupportThreadHandler>()
            .HandleAsync(new GetFeedbackForSupportThreadQuery(conversationId), cancellationToken).ConfigureAwait(false);
        var feedback = report is null
            ? null
            : new SupportThreadFeedback(report.Kind, report.Screen, report.AppVersion, report.TraceId, report.HasSpace, report.HandOverAllowed, report.HandedOver);

        var complaint = view.Report is not { } about
            ? null
            : new SupportThreadComplaint(
                about.Reason, await names.ReportedAsync(about.ReportedKind, about.ReportedId).ConfigureAwait(false), about.NamesMessage, about.Text, about.At);

        return new SupportThreadDetail(
            view.Id.Value, await names.CounterpartAsync(view.CounterpartKind, view.CounterpartId).ConfigureAwait(false), view.State, view.TaskNumber, lines, feedback, complaint);
    }

    public async Task<string?> GetOperatorFirstNameAsync(PlatformActorId @operator, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ISupportOperatorNameReader>().ReadFirstNameAsync(@operator, cancellationToken).ConfigureAwait(false);
    }

    public Task<FeedbackResult> ReplyAsync(Guid conversationId, string? text, OperatorContext @operator, string reason, CancellationToken cancellationToken) =>
        ActAsync(
            (sp, ct) => sp.GetRequiredService<ReplyToSupportThreadHandler>()
                .HandleAsync(new ReplyToSupportThreadCommand(@operator, conversationId, text, reason), ct),
            cancellationToken);

    public Task<FeedbackResult> CloseAsync(Guid conversationId, OperatorContext @operator, string reason, CancellationToken cancellationToken) =>
        ActAsync(
            (sp, ct) => sp.GetRequiredService<OperatorCloseSupportThreadHandler>()
                .HandleAsync(new OperatorCloseSupportThreadCommand(@operator, conversationId, reason), ct),
            cancellationToken);

    public Task<FeedbackResult> LinkTaskAsync(Guid conversationId, int? number, OperatorContext @operator, string reason, CancellationToken cancellationToken) =>
        ActAsync(
            (sp, ct) => sp.GetRequiredService<OperatorLinkSupportTaskHandler>()
                .HandleAsync(new OperatorLinkSupportTaskCommand(@operator, conversationId, number, reason), ct),
            cancellationToken);

    public Task<FeedbackResult> HandOverAsync(Guid conversationId, OperatorContext @operator, string reason, CancellationToken cancellationToken) =>
        ActAsync(
            async (sp, ct) =>
            {
                var report = await sp.GetRequiredService<GetFeedbackForSupportThreadHandler>()
                    .HandleAsync(new GetFeedbackForSupportThreadQuery(conversationId), ct).ConfigureAwait(false)
                    ?? throw new InvalidOperationException("feedback.not_found");
                await sp.GetRequiredService<HandOverFeedbackSubmissionHandler>()
                    .HandleAsync(new HandOverFeedbackSubmissionCommand(new FlowOS.Modules.Platform.Domain.Feedback.FeedbackSubmissionId(report.SubmissionId), @operator, reason), ct)
                    .ConfigureAwait(false);
            },
            cancellationToken);

    private async Task<FeedbackResult> ActAsync(Func<IServiceProvider, CancellationToken, Task> act, CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            await act(scope.ServiceProvider, cancellationToken).ConfigureAwait(false);
            return FeedbackResult.Ok();
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            return FeedbackResult.Fail(ex.Message);
        }
        catch (OperatorAuditFailedException ex)
        {
            _logger.LogError(ex, "The operator audit entry for a support thread could not be written; nothing was done");
            return FeedbackResult.Fail(ErrorAuditFailed);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "An operator act on a support thread failed");
            return FeedbackResult.Fail(ErrorFailed);
        }
    }

    // Names are read once per call and kept: one person or space often stands in several rows.
    private sealed class NameBook(IServiceProvider sp, CancellationToken cancellationToken)
    {
        private readonly Dictionary<Guid, string> _people = [];
        private readonly Dictionary<Guid, string> _spaces = [];
        private readonly Dictionary<Guid, string?> _operators = [];

        public async Task<SupportCounterpart> CounterpartAsync(ConversationPartyKind kind, Guid id) =>
            new(kind, id, kind == ConversationPartyKind.Space ? await SpaceAsync(id).ConfigureAwait(false) : await PersonAsync(id).ConfigureAwait(false));

        // The whole name, unlike a counterpart's: two people with one short name must not be taken for each other in a complaint.
        public async Task<SupportCounterpart> ReportedAsync(ConversationPartyKind kind, Guid id)
        {
            if (kind == ConversationPartyKind.Space)
                return await CounterpartAsync(kind, id).ConfigureAwait(false);

            var full = await sp.GetRequiredService<IStudioOwnerNameReader>().ReadAsync(PlatformActorId.From(id), cancellationToken).ConfigureAwait(false);
            return new SupportCounterpart(kind, id, string.IsNullOrWhiteSpace(full) ? await PersonAsync(id).ConfigureAwait(false) : full.Trim());
        }

        public async Task<string> PersonAsync(Guid id)
        {
            if (_people.TryGetValue(id, out var known))
                return known;

            var full = await sp.GetRequiredService<IStudioOwnerNameReader>().ReadAsync(PlatformActorId.From(id), cancellationToken).ConfigureAwait(false);
            return _people[id] = ShortName(full) ?? "•••" + id.ToString("N")[^4..];
        }

        private async Task<string> SpaceAsync(Guid id)
        {
            if (_spaces.TryGetValue(id, out var known))
                return known;

            var studio = await sp.GetRequiredService<IPlatformAdminStudioRepository>().FindAsync(id, cancellationToken).ConfigureAwait(false);
            return _spaces[id] = studio?.Name ?? "•••" + id.ToString("N")[^4..];
        }

        public async Task<string?> OperatorAsync(PlatformActorId @operator)
        {
            if (_operators.TryGetValue(@operator.Value, out var known))
                return known;

            return _operators[@operator.Value] = await sp.GetRequiredService<ISupportOperatorNameReader>()
                .ReadFirstNameAsync(@operator, cancellationToken).ConfigureAwait(false);
        }

        // «Ірина Сидоренко» → «Ірина С.»: the operator needs to tell people apart, not to read their whole name.
        private static string? ShortName(string? full)
        {
            if (string.IsNullOrWhiteSpace(full))
                return null;
            var parts = full.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return parts.Length < 2 ? parts[0] : parts[0] + " " + parts[^1][0] + ".";
        }
    }
}
