using ProtectYou.Application.Claims;
using ProtectYou.Application.Common;
using ProtectYou.Application.Communications;
using ProtectYou.Application.Documents;
using ProtectYou.Application.Identity;
using ProtectYou.Domain.Audit;
using ProtectYou.Domain.Claims;
using ProtectYou.Domain.Communications;
using ProtectYou.Domain.Documents;
using ProtectYou.Domain.Identity;
using ProtectYou.Domain.Policy;
using ProtectYou.Domain.SharedKernel;
using ProtectYou.Domain.Tests.Support;

namespace ProtectYou.Domain.Tests.Application;

/// <summary>T3.10: the pipeline's step order, replay, conflicts and file compensation, over in-memory ports (Q-07).</summary>
public sealed class CommandPipelineTests
{
    private const string Key = "key-1";
    private const string Hash = "hash-1";

    private static readonly Actor Caller = new(ClaimBuilder.DefaultActorId, "Caller", Role.Adjuster);
    private static readonly Actor Other = new(Guid.Parse("0197a000-0000-7000-8000-000000000002"), "Other", Role.Adjuster);

    private readonly Harness h = new();

    private static CommandEnvelope Envelope(int? version = 1, string hash = Hash) =>
        new(ClaimNumber.Normalize(ClaimBuilder.DefaultNumber), Key, hash, version);

    [Fact]
    public async Task Versioned_command_commits_in_order_and_stores_the_outcome()
    {
        var steps = new VersionedSteps();

        var outcome = await h.Pipeline.ExecuteVersionedAsync(Envelope(), steps, CancellationToken.None);

        var completed = Assert.IsType<CommandOutcome<string>.Completed>(outcome);
        Assert.Equal(200, completed.Status);
        Assert.Equal(2, completed.Version);
        Assert.Equal("described", completed.Response);
        Assert.Equal(CommandCompletion.Committed, completed.Completion);
        Assert.Equal(["Begin", "Add:AuditEvent", "Save", "Commit"], h.Uow.Calls);
        var stored = Assert.Single(h.Idempotency.Records).Value;
        Assert.Equal(Hash, stored.FingerprintHash);
        Assert.Equal(2, stored.CommittedVersion);
        Assert.Equal(200, stored.ResponseStatus);
    }

    [Fact]
    public async Task Calls_after_BeginAsync_use_the_none_token_and_earlier_ones_the_request_token()
    {
        using var cts = new CancellationTokenSource();

        await h.Pipeline.ExecuteVersionedAsync(Envelope(), new VersionedSteps(), cts.Token);

        Assert.Equal(cts.Token, h.Claims.LoadTokens[0]);
        Assert.All(h.Uow.Tokens, t => Assert.Equal(CancellationToken.None, t));
    }

    [Fact]
    public async Task Guard_throws_ArgumentException_for_a_missing_or_unexpected_version()
    {
        await Assert.ThrowsAsync<ArgumentException>(() =>
            h.Pipeline.ExecuteVersionedAsync(Envelope(null), new VersionedSteps(), CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            h.Pipeline.ExecuteAppendAsync(Envelope(1), new AppendSteps(h), CancellationToken.None));
    }

    [Fact]
    public async Task Same_key_with_another_fingerprint_is_KeyReused_and_loads_nothing()
    {
        h.Idempotency.Records[(Caller.UserId, Key)] = new IdempotencyOutcome("other", 200, null, null, null, null, 2);

        var outcome = await h.Pipeline.ExecuteVersionedAsync(Envelope(), new VersionedSteps(), CancellationToken.None);

        Assert.IsType<CommandOutcome<string>.KeyReused>(outcome);
        Assert.Equal(0, h.Claims.LoadCount);
    }

    [Fact]
    public async Task Same_key_and_fingerprint_replays_the_stored_status_without_a_domain_call()
    {
        h.Idempotency.Records[(Caller.UserId, Key)] = new IdempotencyOutcome(Hash, 201, null, null, IdempotencyResourceType.Payment, "7", 2);
        var steps = new VersionedSteps();

        var outcome = await h.Pipeline.ExecuteVersionedAsync(Envelope(), steps, CancellationToken.None);

        var completed = Assert.IsType<CommandOutcome<string>.Completed>(outcome);
        Assert.Equal(201, completed.Status);
        Assert.Equal(new CreatedResource(IdempotencyResourceType.Payment, "7"), completed.Resource);
        Assert.Equal(CommandCompletion.Replayed, completed.Completion);
        Assert.Equal(0, steps.ActCount);
        Assert.Empty(h.Uow.Calls);
    }

    [Fact]
    public async Task Unknown_claim_is_CLAIM_NOT_FOUND()
    {
        h.Claims.Loaded = null;

        var outcome = await h.Pipeline.ExecuteVersionedAsync(Envelope(), new VersionedSteps(), CancellationToken.None);

        Assert.Equal("CLAIM_NOT_FOUND", Assert.IsType<CommandOutcome<string>.Refused>(outcome).Error.Code);
    }

    [Fact]
    public async Task Different_version_is_STALE_VERSION_and_nothing_is_stored()
    {
        var steps = new VersionedSteps();

        var outcome = await h.Pipeline.ExecuteVersionedAsync(Envelope(5), steps, CancellationToken.None);

        var stale = Assert.IsType<CommandOutcome<string>.Refused>(outcome);
        Assert.Equal("STALE_VERSION", stale.Error.Code);
        Assert.Null(stale.RecheckedVersion);
        Assert.Equal(0, steps.ActCount);
        Assert.Empty(h.Uow.Calls);
    }

    [Fact]
    public async Task Own_send_variant_applies_when_the_latest_change_is_the_callers_send_of_that_payment()
    {
        var claim = new ClaimBuilder().WithPayment().Build();
        var payment = claim.Payments.Single();
        h.Claims.Loaded = new LoadedClaim(claim, new PolicyTermsBuilder().Build());
        h.Versions.Change = new VersionChange(Caller, DateTimeOffset.UnixEpoch, AuditEventType.PaymentSent,
            new LinkedEntity(LinkedEntityType.Payment, payment.Id));
        var steps = new VersionedSteps() { OwnSend = payment.Number };

        var outcome = await h.Pipeline.ExecuteVersionedAsync(Envelope(99), steps, CancellationToken.None);

        var error = Assert.IsType<CommandOutcome<string>.Refused>(outcome).Error;
        Assert.Equal("STALE_VERSION", error.Code);
        Assert.Equal("OwnSend", error.Variant);
    }

    [Fact]
    public async Task Domain_refusal_stores_nothing_and_opens_no_transaction()
    {
        var steps = new VersionedSteps() { Refuse = DomainErrors.ClaimNotFound(ClaimNumber.Normalize(ClaimBuilder.DefaultNumber)) };

        var outcome = await h.Pipeline.ExecuteVersionedAsync(Envelope(), steps, CancellationToken.None);

        Assert.IsType<CommandOutcome<string>.Refused>(outcome);
        Assert.Empty(h.Uow.Calls);
        Assert.Empty(h.Idempotency.Records);
    }

    [Fact]
    public async Task No_change_opens_no_transaction_and_writes_no_record()
    {
        var outcome = await h.Pipeline.ExecuteVersionedAsync(Envelope(), new VersionedSteps() { NoChange = true }, CancellationToken.None);

        var completed = Assert.IsType<CommandOutcome<string>.Completed>(outcome);
        Assert.Equal(200, completed.Status);
        Assert.Equal(1, completed.Version);
        Assert.Equal(CommandCompletion.NoChange, completed.Completion);
        Assert.Empty(h.Uow.Calls);
        Assert.Empty(h.Idempotency.Records);
    }

    [Fact]
    public async Task Created_resource_gives_201()
    {
        var steps = new VersionedSteps() { Resource = new CreatedResource(IdempotencyResourceType.Payment, "3") };

        var completed = Assert.IsType<CommandOutcome<string>.Completed>(
            await h.Pipeline.ExecuteVersionedAsync(Envelope(), steps, CancellationToken.None));

        Assert.Equal(201, completed.Status);
        Assert.Equal(IdempotencyResourceType.Payment, h.Idempotency.Records.Single().Value.ResourceType);
    }

    [Fact]
    public async Task Assignee_is_looked_up_only_when_another_user_holds_the_claim()
    {
        h.Users.Known = Other;
        h.SetClaim(new ClaimBuilder().WithAssignee(Other.UserId).Build());
        var steps = new VersionedSteps();
        await h.Pipeline.ExecuteVersionedAsync(Envelope(), steps, CancellationToken.None);
        Assert.Equal(Other, steps.SeenAssignee);
        Assert.Equal(1, h.Users.Lookups);

        var own = new Harness();
        own.SetClaim(new ClaimBuilder().WithAssignee(Caller.UserId).Build());
        var ownSteps = new VersionedSteps();
        await own.Pipeline.ExecuteVersionedAsync(Envelope(), ownSteps, CancellationToken.None);
        Assert.Equal(Caller, ownSteps.SeenAssignee);
        Assert.Equal(0, own.Users.Lookups);

        var none = new Harness();
        var noneSteps = new VersionedSteps();
        await none.Pipeline.ExecuteVersionedAsync(Envelope(), noneSteps, CancellationToken.None);
        Assert.Null(noneSteps.SeenAssignee);
        Assert.Equal(0, none.Users.Lookups);
    }

    [Fact]
    public async Task Unknown_assignee_user_throws()
    {
        h.SetClaim(new ClaimBuilder().WithAssignee(Other.UserId).Build());
        h.Users.Known = null;

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            h.Pipeline.ExecuteVersionedAsync(Envelope(), new VersionedSteps(), CancellationToken.None));
    }

    [Fact]
    public async Task Concurrency_conflict_without_a_stored_record_is_STALE_VERSION_from_the_current_version()
    {
        h.Uow.SaveResult = SaveOutcome.ConcurrencyConflict;

        var outcome = await h.Pipeline.ExecuteVersionedAsync(Envelope(), new VersionedSteps(), CancellationToken.None);

        var stale = Assert.IsType<CommandOutcome<string>.Refused>(outcome);
        Assert.Equal("STALE_VERSION", stale.Error.Code);
        Assert.Equal(h.Claims.Loaded!.Claim.Version, stale.RecheckedVersion);
        Assert.DoesNotContain("Commit", h.Uow.Calls);
    }

    [Fact]
    public async Task Duplicate_key_on_commit_replays_the_twins_outcome()
    {
        h.Uow.CommitResult = SaveOutcome.DuplicateIdempotencyKey;
        h.Uow.OnCommitFailure = () => h.Idempotency.Records[(Caller.UserId, Key)] = new IdempotencyOutcome(Hash, 200, null, null, null, null, 2);

        var outcome = await h.Pipeline.ExecuteVersionedAsync(Envelope(), new VersionedSteps(), CancellationToken.None);

        var replayed = Assert.IsType<CommandOutcome<string>.Completed>(outcome);
        Assert.Equal(200, replayed.Status);
        Assert.Equal(CommandCompletion.Replayed, replayed.Completion);
    }

    [Fact]
    public async Task Hook_refusal_rolls_back_and_refuses()
    {
        var steps = new VersionedSteps() { HookRefusal = DomainErrors.ClaimNotFound(ClaimNumber.Normalize(ClaimBuilder.DefaultNumber)) };

        var outcome = await h.Pipeline.ExecuteVersionedAsync(Envelope(), steps, CancellationToken.None);

        Assert.Null(Assert.IsType<CommandOutcome<string>.Refused>(outcome).RecheckedVersion);
        Assert.Contains("Rollback", h.Uow.Calls);
        Assert.DoesNotContain("Save", h.Uow.Calls);
    }

    [Fact]
    public async Task Exception_after_Begin_rolls_back_and_rethrows()
    {
        h.Uow.SaveThrows = new InvalidOperationException("boom");

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            h.Pipeline.ExecuteVersionedAsync(Envelope(), new VersionedSteps(), CancellationToken.None));

        Assert.Contains("Rollback", h.Uow.Calls);
    }

    [Fact]
    public async Task Append_commits_with_201_and_a_null_committed_version()
    {
        h.SetClaim(new ClaimBuilder().WithAssignee(Other.UserId).Build());
        var steps = new AppendSteps(h);

        var completed = Assert.IsType<CommandOutcome<string>.Completed>(
            await h.Pipeline.ExecuteAppendAsync(Envelope(null), steps, CancellationToken.None));

        Assert.Equal(201, completed.Status);
        Assert.Equal(CommandCompletion.Committed, completed.Completion);
        Assert.Equal(new CreatedResource(IdempotencyResourceType.FileNote, "ref-1"), completed.Resource);
        var stored = h.Idempotency.Records.Single().Value;
        Assert.Null(stored.CommittedVersion);
        Assert.Equal("ref-1", stored.ResourceRef);
        Assert.Empty(h.Store.Deleted);
        Assert.Equal(0, h.Users.Lookups); // R3-3: the claim is assigned to another user, yet an append makes no directory call
    }

    [Fact]
    public async Task Append_refusal_deletes_the_written_files()
    {
        var steps = new AppendSteps(h) { Refuse = DomainErrors.ClaimNotFound(ClaimNumber.Normalize(ClaimBuilder.DefaultNumber)) };

        Assert.IsType<CommandOutcome<string>.Refused>(
            await h.Pipeline.ExecuteAppendAsync(Envelope(null), steps, CancellationToken.None));

        Assert.Equal(["f1"], h.Store.Deleted);
    }

    [Fact]
    public async Task Append_duplicate_key_replays_and_deletes_the_files()
    {
        h.Uow.SaveResult = SaveOutcome.DuplicateIdempotencyKey;
        h.Uow.OnCommitFailure = () => h.Idempotency.Records[(Caller.UserId, Key)] = new IdempotencyOutcome(Hash, 201, null, null, IdempotencyResourceType.FileNote, "twin", null);

        var outcome = await h.Pipeline.ExecuteAppendAsync(Envelope(null), new AppendSteps(h), CancellationToken.None);

        var replayed = Assert.IsType<CommandOutcome<string>.Completed>(outcome);
        Assert.Equal(201, replayed.Status);
        Assert.Equal(CommandCompletion.Replayed, replayed.Completion);
        Assert.Equal(["f1"], h.Store.Deleted);
    }

    [Fact]
    public async Task Append_concurrency_conflict_never_gives_STALE_VERSION_it_throws()
    {
        h.Uow.SaveResult = SaveOutcome.ConcurrencyConflict;

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            h.Pipeline.ExecuteAppendAsync(Envelope(null), new AppendSteps(h), CancellationToken.None));

        Assert.Equal(["f1"], h.Store.Deleted);
    }

    [Fact]
    public async Task Exception_before_commit_deletes_the_files()
    {
        h.Uow.SaveThrows = new InvalidOperationException("boom");

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            h.Pipeline.ExecuteAppendAsync(Envelope(null), new AppendSteps(h), CancellationToken.None));

        Assert.Equal(["f1"], h.Store.Deleted);
    }

    [Fact]
    public async Task Exception_from_CommitAsync_keeps_the_files_for_the_orphan_sweep()
    {
        h.Uow.CommitThrows = new InvalidOperationException("commit failed");

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            h.Pipeline.ExecuteAppendAsync(Envelope(null), new AppendSteps(h), CancellationToken.None));

        Assert.Empty(h.Store.Deleted);
        Assert.Contains("Rollback", h.Uow.Calls);
    }

    [Fact]
    public void Discard_swallows_IO_and_access_errors_and_continues()
    {
        h.Store.Throw["a"] = new IOException();
        h.Store.Throw["b"] = new UnauthorizedAccessException();

        h.Filing.Discard(["a", "b", "c"]);

        Assert.Equal(["c"], h.Store.Deleted);
    }

    [Fact]
    public void Discard_lets_other_exceptions_escape()
    {
        h.Store.Throw["a"] = new InvalidOperationException();

        Assert.Throws<InvalidOperationException>(() => h.Filing.Discard(["a"]));
    }

    // ---- test doubles ----------------------------------------------------------------------------------------

    private sealed class Harness
    {
        public Harness()
        {
            Claims = new FakeClaims(new LoadedClaim(new ClaimBuilder().Build(), new PolicyTermsBuilder().Build()));
            Idempotency = new FakeIdempotency();
            Uow = new FakeUow();
            Versions = new FakeVersions();
            Users = new FakeUsers();
            Store = new FakeStore();
            var defaults = new FakeDefaults();
            var time = new FixedTime();
            Filing = new DocumentFiling(Store, defaults, time);
            var letters = new LetterWriter(new LetterComposer(), new NoRenderer(), defaults, Uow);
            Pipeline = new CommandPipeline(new FakeActor(), Claims, Idempotency, Uow, Versions, Users, letters, Filing, defaults, time);
        }

        public FakeClaims Claims { get; }

        public FakeIdempotency Idempotency { get; }

        public FakeUow Uow { get; }

        public FakeVersions Versions { get; }

        public FakeUsers Users { get; }

        public FakeStore Store { get; }

        public DocumentFiling Filing { get; }

        public CommandPipeline Pipeline { get; }

        public void SetClaim(Claim claim) => Claims.Loaded = new LoadedClaim(claim, new PolicyTermsBuilder().Build());
    }

    private sealed class FixedTime : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => CommandContextBuilder.DefaultNow;
    }

    private sealed class FakeActor : ICurrentActor
    {
        public Actor Actor => Caller;
    }

    private sealed class FakeDefaults : IBusinessDefaults
    {
        public BusinessDefaultsSnapshot Current { get; } = CommandContextBuilder.DefaultSnapshot();
    }

    private sealed class NoRenderer : ILetterRenderer
    {
        public RenderedLetter Render(LetterDraft draft) => new("s", "b");
    }

    private sealed class FakeClaims(LoadedClaim? loaded) : IClaimStore
    {
        public LoadedClaim? Loaded { get; set; } = loaded;

        public int LoadCount { get; private set; }

        public List<CancellationToken> LoadTokens { get; } = [];

        public Task<LoadedClaim?> LoadAsync(ClaimNumber number, CancellationToken ct)
        {
            LoadCount++;
            LoadTokens.Add(ct);
            return Task.FromResult(Loaded);
        }

        public Task<DuplicateCandidate?> FindDuplicateCandidateAsync(ClaimNumber number, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<DuplicateCandidate?> LockDuplicateCandidateAsync(Guid claimId, CancellationToken ct) =>
            throw new NotSupportedException();
    }

    private sealed class FakeIdempotency : IIdempotencyStore
    {
        public Dictionary<(Guid, string), IdempotencyOutcome> Records { get; } = [];

        public Task<IdempotencyOutcome?> FindAsync(Guid actorId, string key, CancellationToken ct) =>
            Task.FromResult(Records.GetValueOrDefault((actorId, key)));

        public void Add(Guid actorId, string key, IdempotencyOutcome outcome) => Records[(actorId, key)] = outcome;
    }

    private sealed class FakeUow : IUnitOfWork
    {
        private readonly Dictionary<(Guid, string), IdempotencyOutcome> committed = [];

        public List<string> Calls { get; } = [];

        public List<CancellationToken> Tokens { get; } = [];

        public SaveOutcome SaveResult { get; set; } = SaveOutcome.Saved;

        public SaveOutcome CommitResult { get; set; } = SaveOutcome.Saved;

        public Exception? SaveThrows { get; set; }

        public Exception? CommitThrows { get; set; }

        public Action? OnCommitFailure { get; set; }

        public Task BeginAsync(CancellationToken ct)
        {
            Calls.Add("Begin");
            Tokens.Add(ct);
            return Task.CompletedTask;
        }

        public void Add(AuditEvent auditEvent) => Calls.Add("Add:AuditEvent");

        public void Add(Letter letter) => Calls.Add("Add:Letter");

        public void Add(FileNote note) => Calls.Add("Add:FileNote");

        public void Add(Message message) => Calls.Add("Add:Message");

        public void Add(DocumentRecord document) => Calls.Add("Add:Document");

        public Task<SaveOutcome> SaveAsync(CancellationToken ct)
        {
            Calls.Add("Save");
            Tokens.Add(ct);
            if (SaveThrows is not null)
            {
                throw SaveThrows;
            }

            return Task.FromResult(Fail(SaveResult));
        }

        public Task<SaveOutcome> CommitAsync(CancellationToken ct)
        {
            Calls.Add("Commit");
            Tokens.Add(ct);
            if (CommitThrows is not null)
            {
                throw CommitThrows;
            }

            return Task.FromResult(Fail(CommitResult));
        }

        public Task RollbackAsync(CancellationToken ct)
        {
            Calls.Add("Rollback");
            return Task.CompletedTask;
        }

        // A non-Saved outcome clears the tracker: the record this request added is gone (CP-8).
        private SaveOutcome Fail(SaveOutcome outcome)
        {
            if (outcome != SaveOutcome.Saved)
            {
                _ = committed;
                OnCommitFailure?.Invoke();
            }

            return outcome;
        }
    }

    private sealed class FakeVersions : IVersionChangeReader
    {
        public VersionChange Change { get; set; } =
            new(Other, DateTimeOffset.UnixEpoch, AuditEventType.FollowUpDateSet, null);

        public Task<VersionChange> GetAsync(Guid claimId, int claimVersion, CancellationToken ct) => Task.FromResult(Change);
    }

    private sealed class FakeUsers : IUserDirectory
    {
        public Actor? Known { get; set; }

        public int Lookups { get; private set; }

        public Task<User?> FindByUsernameAsync(string username, CancellationToken ct) => throw new NotSupportedException();

        public Task<CurrentUser?> FindUserAsync(Guid userId, CancellationToken ct) => throw new NotSupportedException();

        public Task<Actor?> FindActorAsync(Guid userId, CancellationToken ct)
        {
            Lookups++;
            return Task.FromResult(Known);
        }
    }

    private sealed class FakeStore : IDocumentStore
    {
        public List<string> Deleted { get; } = [];

        public Dictionary<string, Exception> Throw { get; } = [];

        public Stream OpenWrite(string storageKey) => throw new NotSupportedException();

        public Stream OpenRead(string storageKey) => throw new NotSupportedException();

        public void Delete(string storageKey)
        {
            if (Throw.TryGetValue(storageKey, out var ex))
            {
                throw ex;
            }

            Deleted.Add(storageKey);
        }

        public IReadOnlyList<string> ListOlderThan(DateTimeOffset instant) => [];
    }

    private sealed record TestEvent : ClaimDomainEvent
    {
        [System.Diagnostics.CodeAnalysis.SetsRequiredMembers]
        public TestEvent(Guid auditEventId)
            : base(null, null, null, new AuditSummaryBuilder(CommandContextBuilder.DefaultSnapshot().Currencies).Build(), new LinkedEntity(LinkedEntityType.Claim, Guid.CreateVersion7()))
        {
            AuditEventId = auditEventId;
        }

        public override AuditEventType Type => AuditEventType.FollowUpDateSet;
    }

    private sealed class VersionedSteps : IVersionedCommandSteps<NoPreparation, string>
    {
        public int ActCount { get; private set; }

        public bool NoChange { get; init; }

        public DomainError? Refuse { get; init; }

        public DomainError? HookRefusal { get; init; }

        public CreatedResource? Resource { get; init; }

        public int? OwnSend { get; init; }

        public Actor? SeenAssignee { get; private set; }

        int? IVersionedCommandSteps<NoPreparation, string>.OwnSendPaymentNumber => OwnSend;

        public Task<Result<NoPreparation>> PrepareAsync(LoadedClaim loaded, Actor actor, CancellationToken ct) =>
            Task.FromResult(Result<NoPreparation>.Success(default));

        public Result<ClaimDomainEvent?> Act(LoadedClaim loaded, NoPreparation prepared, Actor actor, CommandContext ctx)
        {
            ActCount++;
            SeenAssignee = ctx.Assignee;
            if (Refuse is not null)
            {
                return Result<ClaimDomainEvent?>.Failure(Refuse);
            }

            if (NoChange)
            {
                return Result<ClaimDomainEvent?>.Success(null);
            }

            PrivateAccess.Set(loaded.Claim, nameof(Claim.Version), loaded.Claim.Version + 1);
            return Result<ClaimDomainEvent?>.Success(new TestEvent(Guid.CreateVersion7(ctx.Now)));
        }

        public Task<string> DescribeAsync(LoadedClaim loaded, Actor actor, DateTimeOffset now, CancellationToken ct) =>
            Task.FromResult("described");

        CreatedResource? IVersionedCommandSteps<NoPreparation, string>.Created(LoadedClaim loaded, ClaimDomainEvent domainEvent) => Resource;

        Task<DomainError?> IVersionedCommandSteps<NoPreparation, string>.WithinTransactionAsync(
            LoadedClaim loaded, NoPreparation prepared, ClaimDomainEvent domainEvent, Actor actor, CommandContext ctx, CancellationToken ct) =>
            Task.FromResult(HookRefusal);
    }

    private sealed class AppendSteps(Harness harness) : IAppendCommandSteps<string, string>
    {
        public DomainError? Refuse { get; init; }

        public IdempotencyResourceType ResourceType => IdempotencyResourceType.FileNote;

        public IReadOnlyList<string> WrittenStorageKeys => ["f1"];

        public Result<string> Act(LoadedClaim loaded, Actor actor, CommandContext ctx) =>
            Refuse is null ? Result<string>.Success("act") : Result<string>.Failure(Refuse);

        public string Stage(string act, IUnitOfWork unitOfWork, Actor actor, CommandContext ctx)
        {
            unitOfWork.Add(AuditEvent.Create(Guid.CreateVersion7(), loadedId(), AuditEventType.FileNoteAdded, actor.UserId, ctx.Now, null,
                new AuditSummaryBuilder(ctx.Defaults.Currencies).Build(), null, new LinkedEntity(LinkedEntityType.FileNote, Guid.CreateVersion7()), null));
            return "ref-1";
        }

        public Task<string> DescribeAsync(LoadedClaim loaded, string resourceRef, DateTimeOffset now, CancellationToken ct) =>
            Task.FromResult(resourceRef);

        private Guid loadedId() => harness.Claims.Loaded!.Claim.Id;
    }
}
