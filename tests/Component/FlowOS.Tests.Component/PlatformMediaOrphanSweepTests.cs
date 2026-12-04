// SPDX-License-Identifier: Apache-2.0
using System.Runtime.CompilerServices;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Media;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Media;
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Web.Media;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #12136 — the operator's sweep of p. files no row names: a dry run by default, a delete only with a reason, one audit
// entry per file with its person as the subject, and nothing deleted that is named, recent, or not a person's key.
public sealed class PlatformMediaOrphanSweepTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Old = Now.AddDays(-30);
    private static readonly Guid Owner = Guid.NewGuid();
    private static readonly OperatorContext Operator = new(PlatformActorId.From(Guid.NewGuid()));

    private readonly MemoryStore _store = new();
    private readonly IOperatorAuditRepository _auditRepository = Substitute.For<IOperatorAuditRepository>();
    private readonly List<OperatorAuditEntry> _entries = [];

    public PlatformMediaOrphanSweepTests() =>
        _auditRepository.When(r => r.Add(Arg.Any<OperatorAuditEntry>())).Do(c => _entries.Add(c.Arg<OperatorAuditEntry>()));

    [Fact]
    public void Plan_KeepsANamedKey_SkipsARecentOne_AndOneThatIsNotAPersonsKey()
    {
        var named = Key(Owner);
        var orphan = Key(Owner);
        var recent = Key(Owner);
        var tenant = $"t.{Guid.NewGuid():N}.{Guid.NewGuid():N}";
        var stored = new[]
        {
            Asset(named, Old), Asset(orphan, Old), Asset(recent, Now.AddMinutes(-5)),
            Asset(tenant, Old), Asset("p.not-a-key", Old),
        };

        var plan = PlatformMediaOrphanPlan.Of(stored, new Dictionary<string, string> { [named] = "db:platform.users.avatar_ref" }, Now - PlatformMediaOrphanSweep.MinimumAge);

        var only = Assert.Single(plan.Orphans);
        Assert.Equal(orphan, only.Key);
        Assert.Equal(Owner, only.OwnerId);
        Assert.Equal((1, 1, 2), (plan.Referenced, plan.TooRecent, plan.Unrecognised));
        Assert.Equal(1, plan.ReferencedBy["db:platform.users.avatar_ref"]);
    }

    [Fact]
    public void Plan_AKeyExactlyAtTheAgeFloor_IsAnOrphan_AndOneSecondYoungerIsNot()
    {
        var cutoff = Now - PlatformMediaOrphanSweep.MinimumAge;
        var atFloor = Key(Owner);
        var younger = Key(Owner);

        var plan = PlatformMediaOrphanPlan.Of([Asset(atFloor, cutoff), Asset(younger, cutoff.AddSeconds(1))], new Dictionary<string, string>(), cutoff);

        Assert.Equal(atFloor, Assert.Single(plan.Orphans).Key);
    }

    [Fact]
    public async Task ADryRun_ReportsTheOrphans_AndDeletesAndAuditsNothing()
    {
        var orphan = Key(Owner);
        _store.Add(orphan, Old);

        var report = await Sweep(new Dictionary<string, string>()).RunAsync(Operator, delete: false, reason: null, CancellationToken.None);

        Assert.Equal(orphan, Assert.Single(report.Orphans).Key);
        Assert.False(report.Deleting);
        Assert.Equal(0, report.Deleted);
        Assert.Empty(_store.Deleted);
        Assert.Empty(_entries);
    }

    [Fact]
    public async Task ADelete_RemovesOnlyTheOrphans_AndAuditsEachAgainstItsPerson()
    {
        var named = Key(Owner);
        var orphan = Key(Owner);
        var recent = Key(Owner);
        _store.Add(named, Old);
        _store.Add(orphan, Old);
        _store.Add(recent, Now.AddMinutes(-1));

        var report = await Sweep(new Dictionary<string, string> { [named] = "db:t.c" })
            .RunAsync(Operator, delete: true, reason: "#12136 avatars replaced before #12135", CancellationToken.None);

        Assert.Equal([orphan], _store.Deleted);
        Assert.Equal(1, report.Deleted);
        var entry = Assert.Single(_entries);
        Assert.Equal(OperatorAuditActions.MediaOrphansDelete, entry.Action);
        Assert.Equal(Owner, entry.SubjectId);
        Assert.Equal(Operator.Actor, entry.ActorId);
        Assert.Equal(OperatorAuditSubjectKind.User, entry.SubjectKind);
        Assert.Equal($"#12136 avatars replaced before #12135 · {orphan}", entry.Reason);
        Assert.Empty(entry.Changes);
        await _auditRepository.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ADelete_WithoutAReason_IsRefused_BeforeAnythingIsListed()
    {
        _store.Add(Key(Owner), Old);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Sweep(new Dictionary<string, string>()).RunAsync(Operator, delete: true, reason: " ", CancellationToken.None));

        Assert.Equal("media.sweep_reason_required", ex.Message);
        Assert.Empty(_store.Deleted);
    }

    [Fact]
    public async Task AFailedScan_DeletesNothing()
    {
        _store.Add(Key(Owner), Old);
        var scanner = Substitute.For<IMediaReferenceScanner>();
        scanner.FindReferencedKeysAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns<IReadOnlyDictionary<string, string>>(_ => throw new InvalidOperationException("db down"));

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Sweep(scanner).RunAsync(Operator, delete: true, reason: "r", CancellationToken.None));

        Assert.Empty(_store.Deleted);
        Assert.Empty(_entries);
    }

    // Review of #12139: the entry is saved before the file goes, so a failed save leaves the file, never a file gone unaudited.
    [Fact]
    public async Task AFailedAuditSave_LeavesTheFile()
    {
        _store.Add(Key(Owner), Old);
        _auditRepository.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(_ => throw new InvalidOperationException("db down"));

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Sweep(new Dictionary<string, string>()).RunAsync(Operator, delete: true, reason: "r", CancellationToken.None));

        Assert.Empty(_store.Deleted);
    }

    private PlatformMediaOrphanSweep Sweep(IReadOnlyDictionary<string, string> referenced)
    {
        var scanner = Substitute.For<IMediaReferenceScanner>();
        scanner.FindReferencedKeysAsync("p.", Arg.Any<CancellationToken>()).Returns(referenced);
        return Sweep(scanner);
    }

    private PlatformMediaOrphanSweep Sweep(IMediaReferenceScanner scanner) =>
        new(_store, scanner, new OperatorAuditTrail(_auditRepository), _auditRepository, new FixedClock(Now),
            NullLogger<PlatformMediaOrphanSweep>.Instance);

    private static string Key(Guid owner) => $"p.{owner:N}.{Guid.NewGuid():N}";

    private static StoredMediaAsset Asset(string key, DateTimeOffset at) => new(MediaRef.From(key), at);

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class MemoryStore : IMediaStore
    {
        private readonly List<StoredMediaAsset> _assets = [];

        public List<string> Deleted { get; } = [];

        public void Add(string key, DateTimeOffset at) => _assets.Add(Asset(key, at));

        public Task PutAsync(MediaRef reference, MediaVariant variant, MediaContent content, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task<MediaContent?> GetAsync(MediaRef reference, MediaVariant variant, CancellationToken cancellationToken = default) =>
            Task.FromResult<MediaContent?>(null);

        public Task DeleteAsync(MediaRef reference, CancellationToken cancellationToken = default)
        {
            Deleted.Add(reference.Key);
            return Task.CompletedTask;
        }

        public async IAsyncEnumerable<StoredMediaAsset> ListAsync(
            string keyPrefix, [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            foreach (var asset in _assets.Where(a => a.Reference.Key.StartsWith(keyPrefix, StringComparison.Ordinal)))
                yield return asset;
            await Task.CompletedTask;
        }
    }
}
