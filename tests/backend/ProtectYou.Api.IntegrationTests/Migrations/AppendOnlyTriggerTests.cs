using Npgsql;
using ProtectYou.Api.IntegrationTests.Infrastructure;
using static ProtectYou.Api.IntegrationTests.Infrastructure.TestDatabase;

namespace ProtectYou.Api.IntegrationTests.Migrations;

/// <summary>
/// Task T1.08: the <c>0002_AppendOnlyTriggers</c> row triggers (design.md "Append-only enforcement", HLD-9.7, LD-08):
/// <c>UPDATE</c> and <c>DELETE</c> are rejected on each append-only table and on <c>claimants</c>; a <c>payments</c> update
/// may change only the status and confirmation columns, only from <c>Requested</c> to a permitted MVP successor;
/// <c>claims</c> rows are updated but never deleted; the statement-level <c>TRUNCATE</c> of <c>reseed</c> still works.
/// </summary>
/// <remarks>
/// Each test seeds one row per table with constant SQL inside a transaction and rolls the transaction back at the end,
/// so nothing is left in <c>protectyou_test</c>; a rejected statement is isolated in a savepoint.
/// </remarks>
[Collection(TestDatabase.Collection)]
public sealed class AppendOnlyTriggerTests(TestDatabase database)
{
    private const string AppendOnly = "append-only table";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    /// <summary>The eight <c>platform.reject_change()</c> tables and <c>claimants</c>, each with a no-op update and a delete of its seeded row.</summary>
    public static TheoryData<string, string, string> RejectChangeTables => new()
    {
        { "claims.reserve_movements", "update claims.reserve_movements set reason = reason where id = @id", "delete from claims.reserve_movements where id = @id" },
        { "claims.payment_state_changes", "update claims.payment_state_changes set reason = reason where id = @id", "delete from claims.payment_state_changes where id = @id" },
        { "claims.file_notes", "update claims.file_notes set text = text where id = @id", "delete from claims.file_notes where id = @id" },
        { "documents.documents", "update documents.documents set document_type = document_type where id = @id", "delete from documents.documents where id = @id" },
        { "communications.messages", "update communications.messages set text = text where id = @id", "delete from communications.messages where id = @id" },
        { "communications.message_attachments", "update communications.message_attachments set document_id = document_id where message_id = @id", "delete from communications.message_attachments where message_id = @id" },
        { "communications.letters", "update communications.letters set subject = subject where id = @id", "delete from communications.letters where id = @id" },
        { "audit.audit_events", "update audit.audit_events set reason = reason where id = @id", "delete from audit.audit_events where id = @id" },
        { "claims.claimants", "update claims.claimants set name = name where id = @id", "delete from claims.claimants where id = @id" },
    };

    [Theory]
    [MemberData(nameof(RejectChangeTables))]
    public async Task Update_and_delete_are_rejected(string table, string update, string delete)
    {
        await using var connection = await database.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync(Cancellation);
        var rows = await Rows.SeedAsync(connection, transaction);
        var id = rows.IdOf(table);

        await AssertRejectedAsync(connection, transaction, update, id, AppendOnly);
        await AssertRejectedAsync(connection, transaction, delete, id, AppendOnly);

        await transaction.RollbackAsync(Cancellation);
    }

    [Fact]
    public async Task Claims_are_updated_but_never_deleted()
    {
        await using var connection = await database.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync(Cancellation);
        var rows = await Rows.SeedAsync(connection, transaction);

        Assert.Equal(1, await ExecuteAsync(connection, transaction, "update claims.claims set follow_up_date = date '2030-01-01', version = version + 1 where id = @id", ("id", rows.Claim)));
        await AssertRejectedAsync(connection, transaction, "delete from claims.claims where id = @id", rows.Claim, AppendOnly);

        await transaction.RollbackAsync(Cancellation);
    }

    [Theory]
    [InlineData("update claims.payments set status = 'Confirmed', reference = 'SIM-TRG-1', confirmed_at = now() where id = @id")]
    [InlineData("update claims.payments set status = 'Failed', failure_reason = 'Bank rejected the transfer.' where id = @id")]
    [InlineData("update claims.payments set status = 'Cancelled', cancel_reason = 'Raised against the wrong payee.' where id = @id")]
    public async Task A_requested_payment_moves_to_a_permitted_successor(string update)
    {
        await using var connection = await database.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync(Cancellation);
        var rows = await Rows.SeedAsync(connection, transaction);

        Assert.Equal(1, await ExecuteAsync(connection, transaction, update, ("id", rows.Payment)));

        await transaction.RollbackAsync(Cancellation);
    }

    [Theory]
    [InlineData("update claims.payments set gross_amount = 2000, net_amount = 1900 where id = @id", "payment update may change only status and confirmation columns")]
    [InlineData("update claims.payments set status = 'Cancelled', cancel_reason = 'Wrong payee entered here.', payee_id = gen_random_uuid() where id = @id", "payment update may change only status and confirmation columns")]
    [InlineData("update claims.payments set status = 'Requested' where id = @id", "payment status change not permitted")]
    [InlineData("update claims.payments set failure_reason = 'Not a status change.' where id = @id", "payment status change not permitted")]
    public async Task Any_other_payment_update_is_rejected(string update, string message)
    {
        await using var connection = await database.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync(Cancellation);
        var rows = await Rows.SeedAsync(connection, transaction);

        await AssertRejectedAsync(connection, transaction, update, rows.Payment, message);

        await transaction.RollbackAsync(Cancellation);
    }

    private const string ConfirmUpdate = "update claims.payments set status = 'Confirmed', reference = 'SIM-TRG-2', confirmed_at = now() where id = @id";
    private const string FailUpdate = "update claims.payments set status = 'Failed', failure_reason = 'Bank rejected the transfer.' where id = @id";
    private const string CancelUpdate = "update claims.payments set status = 'Cancelled', cancel_reason = 'Raised against the wrong payee.' where id = @id";
    private const string AuthoriseUpdate = "update claims.payments set status = 'Authorised' where id = @id";
    private const string RejectUpdate = "update claims.payments set status = 'Rejected' where id = @id";
    private const string StatusNotPermitted = "payment status change not permitted";

    /// <summary>Inserts a second payment of the seeded claim in <paramref name="status"/>, needing approval (Stretch 2, migration 0004).</summary>
    private static async Task<Guid> InsertApprovalPaymentAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Rows rows, string status)
    {
        var id = Guid.NewGuid();
        var user = await ScalarGuidAsync(connection, transaction, "select requested_by from claims.payments where id = @id", rows.Payment);
        await ExecuteAsync(
            connection,
            transaction,
            "insert into claims.payments (id, claim_id, payment_number, cost_type, payee_type, payee_id, currency, gross_amount, excess_applied, net_amount, status, requested_at, requested_by, requires_approval, approval_trigger) "
            + "values (@id, @claim, 2, 'Indemnity', 'Claimant', @payee, 'INR', 600000, 100, 599900, @status, now(), @user, true, 'PaymentAmount')",
            ("id", id), ("claim", rows.Claim), ("payee", rows.Claimant), ("status", status), ("user", user));
        return id;
    }

    private static async Task<Guid> ScalarGuidAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, string sql, Guid id)
    {
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        command.Parameters.AddWithValue("id", id);
        return (Guid)(await command.ExecuteScalarAsync(Cancellation))!;
    }

    [Theory]
    [InlineData("Requested", "approve")]
    [InlineData("Requested", "reject")]
    [InlineData("Requested", "cancel")]
    [InlineData("Authorised", "confirm")]
    [InlineData("Authorised", "fail")]
    [InlineData("Authorised", "cancel")]
    public async Task A_payment_needing_approval_moves_only_to_its_permitted_successors(string from, string step)
    {
        await using var connection = await database.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync(Cancellation);
        var rows = await Rows.SeedAsync(connection, transaction);
        var id = await InsertApprovalPaymentAsync(connection, transaction, rows, from);
        var update = step switch
        {
            "approve" => AuthoriseUpdate,
            "reject" => RejectUpdate,
            "confirm" => ConfirmUpdate,
            "fail" => FailUpdate,
            _ => CancelUpdate,
        };

        Assert.Equal(1, await ExecuteAsync(connection, transaction, update, ("id", id)));

        await transaction.RollbackAsync(Cancellation);
    }

    [Theory]
    [InlineData("Requested", "confirm")]
    [InlineData("Requested", "fail")]
    [InlineData("Authorised", "reject")]
    [InlineData("Authorised", "approve")]
    [InlineData("Rejected", "cancel")]
    [InlineData("Rejected", "approve")]
    public async Task A_payment_needing_approval_cannot_skip_or_leave_a_final_status(string from, string step)
    {
        await using var connection = await database.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync(Cancellation);
        var rows = await Rows.SeedAsync(connection, transaction);
        var id = await InsertApprovalPaymentAsync(connection, transaction, rows, from);
        var update = step switch
        {
            "approve" => AuthoriseUpdate,
            "reject" => RejectUpdate,
            "confirm" => ConfirmUpdate,
            "fail" => FailUpdate,
            _ => CancelUpdate,
        };

        await AssertRejectedAsync(connection, transaction, update, id, StatusNotPermitted);

        await transaction.RollbackAsync(Cancellation);
    }

    [Fact]
    public async Task A_final_payment_cannot_change_status_again()
    {
        await using var connection = await database.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync(Cancellation);
        var rows = await Rows.SeedAsync(connection, transaction);
        await ExecuteAsync(connection, transaction, "update claims.payments set status = 'Failed', failure_reason = 'Bank rejected the transfer.' where id = @id", ("id", rows.Payment));

        await AssertRejectedAsync(
            connection,
            transaction,
            "update claims.payments set status = 'Cancelled', cancel_reason = 'Too late to cancel now.' where id = @id",
            rows.Payment,
            "payment status change not permitted");

        await transaction.RollbackAsync(Cancellation);
    }

    [Fact]
    public async Task Payments_are_never_deleted()
    {
        await using var connection = await database.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync(Cancellation);
        var rows = await Rows.SeedAsync(connection, transaction);

        await AssertRejectedAsync(connection, transaction, "delete from claims.payments where id = @id", rows.Payment, "payments rows are never deleted");

        await transaction.RollbackAsync(Cancellation);
    }

    [Fact]
    public async Task Truncate_is_not_caught_by_the_row_triggers()
    {
        await using var connection = await database.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync(Cancellation);
        await Rows.SeedAsync(connection, transaction);

        await ExecuteAsync(
            connection,
            transaction,
            "truncate claims.reserve_movements, claims.payment_state_changes, claims.file_notes, documents.documents, communications.messages, "
            + "communications.message_attachments, communications.letters, audit.audit_events, claims.payments, claims.claimants, claims.claims restart identity cascade");

        foreach (var table in new[] { "claims.claims", "claims.payments", "audit.audit_events", "communications.message_attachments" })
        {
            Assert.Equal(0L, await ScalarAsync(connection, transaction, "select count(*) from " + table));
        }

        // Rolled back: the truncate took effect only inside this transaction.
        await transaction.RollbackAsync(Cancellation);
    }

    private static async Task AssertRejectedAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, string sql, Guid id, string message)
    {
        await transaction.SaveAsync("attempt", Cancellation);
        var refusal = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(connection, transaction, sql, ("id", id)));
        await transaction.RollbackAsync("attempt", Cancellation);

        Assert.Equal(PostgresErrorCodes.RaiseException, refusal.SqlState);
        Assert.Equal(message, refusal.MessageText);
    }

    /// <summary>One row in every table the triggers guard, with the parent rows they need, all in the caller's transaction.</summary>
    private sealed record Rows(Guid Claim, Guid Claimant, Guid AuditEvent, Guid ReserveMovement, Guid Payment, Guid PaymentStateChange, Guid FileNote, Guid Document, Guid Message, Guid Letter)
    {
        public Guid IdOf(string table) => table switch
        {
            "claims.reserve_movements" => ReserveMovement,
            "claims.payment_state_changes" => PaymentStateChange,
            "claims.file_notes" => FileNote,
            "documents.documents" => Document,
            "communications.messages" => Message,
            "communications.message_attachments" => Message,
            "communications.letters" => Letter,
            "audit.audit_events" => AuditEvent,
            "claims.claimants" => Claimant,
            _ => throw new ArgumentOutOfRangeException(nameof(table), table, "Not a seeded table."),
        };

        public static async Task<Rows> SeedAsync(NpgsqlConnection connection, NpgsqlTransaction transaction)
        {
            var user = Guid.NewGuid();
            var holder = Guid.NewGuid();
            var policy = Guid.NewGuid();
            var repairer = Guid.NewGuid();
            var rows = new Rows(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
            var number = $"IN-MOT-{Random.Shared.Next(0, 1_000_000):D6}";

            async Task Insert(string sql, params (string Name, object? Value)[] values) =>
                await ExecuteAsync(connection, transaction, sql, values);

            await Insert(
                "insert into identity.users (id, username, display_name, role, password_hash) values (@id, @name, 'Trigger Adjuster', 'Adjuster', 'not-a-hash')",
                ("id", user), ("name", "trg-" + user.ToString("N")));
            await Insert("insert into policy.policyholders (id, name) values (@id, 'Trigger Holder')", ("id", holder));
            await Insert(
                "insert into policy.policies (id, policy_number, line, market, currency, inception_date, expiry_date, policyholder_id, excess_amount, risk_kind, vehicle_registration, vehicle_make, vehicle_model) "
                + "values (@id, @number, 'Motor', 'IN', 'INR', date '2026-01-01', date '2026-12-31', @holder, 100, 'Vehicle', 'TR 01', 'Maruti', 'Swift')",
                ("id", policy), ("number", "TRG-" + policy.ToString("N")), ("holder", holder));
            await Insert(
                "insert into claims.claims (id, claim_number, policy_id, market, line, currency, status, assignee_id, reported_at, loss_description, date_of_loss, loss_location, version) "
                + "values (@id, @number, @policy, 'IN', 'Motor', 'INR', 'InAssessment', @user, now(), 'Rear bumper damaged.', date '2026-06-01', 'Car park', 2)",
                ("id", rows.Claim), ("number", number), ("policy", policy), ("user", user));
            await Insert(
                "insert into claims.claimants (id, claim_id, name, phone, email, address) values (@id, @claim, 'Trigger Claimant', '+91 0', 'c@example.invalid', '1 Road')",
                ("id", rows.Claimant), ("claim", rows.Claim));
            await Insert(
                "insert into audit.audit_events (id, claim_id, event_type, actor_id, occurred_at, summary) values (@id, @claim, 'ReserveSet', @user, now(), '{\"changes\":[],\"facts\":{}}'::jsonb)",
                ("id", rows.AuditEvent), ("claim", rows.Claim), ("user", user));
            await Insert(
                "insert into claims.reserve_movements (id, claim_id, cost_type, kind, currency, delta_amount, resulting_total, actor_id, occurred_at, audit_event_id) "
                + "values (@id, @claim, 'Indemnity', 'Initial', 'INR', 1000, 1000, @user, now(), @audit)",
                ("id", rows.ReserveMovement), ("claim", rows.Claim), ("user", user), ("audit", rows.AuditEvent));
            await Insert(
                "insert into claims.payments (id, claim_id, payment_number, cost_type, payee_type, payee_id, currency, gross_amount, excess_applied, net_amount, status, requested_at, requested_by) "
                + "values (@id, @claim, 1, 'Indemnity', 'Claimant', @payee, 'INR', 1000, 100, 900, 'Requested', now(), @user)",
                ("id", rows.Payment), ("claim", rows.Claim), ("payee", rows.Claimant), ("user", user));
            await Insert(
                "insert into claims.payment_state_changes (id, payment_id, from_status, to_status, actor_id, occurred_at, audit_event_id) values (@id, @payment, null, 'Requested', @user, now(), @audit)",
                ("id", rows.PaymentStateChange), ("payment", rows.Payment), ("user", user), ("audit", rows.AuditEvent));
            await Insert(
                "insert into claims.file_notes (id, claim_id, text, author_id, created_at) values (@id, @claim, 'Called the claimant.', @user, now())",
                ("id", rows.FileNote), ("claim", rows.Claim), ("user", user));
            await Insert(
                "insert into documents.documents (id, claim_id, document_type, original_file_name, size_bytes, content_type, storage_key, uploaded_by, uploaded_at) "
                + "values (@id, @claim, 'Photo', 'front.jpg', 1024, 'image/jpeg', @key, @user, now())",
                ("id", rows.Document), ("claim", rows.Claim), ("key", "trg-" + rows.Document.ToString("N")), ("user", user));
            await Insert(
                "insert into repairer_network.repairers (id, name, repairer_type, market) values (@id, 'Trigger Motors', 'MotorRepairer', 'IN')",
                ("id", repairer));
            await Insert(
                "insert into communications.messages (id, claim_id, repairer_id, direction, text, recorded_by, occurred_at) values (@id, @claim, @repairer, 'Outbound', 'Please quote.', @user, now())",
                ("id", rows.Message), ("claim", rows.Claim), ("repairer", repairer), ("user", user));
            await Insert(
                "insert into communications.message_attachments (message_id, document_id) values (@message, @document)",
                ("message", rows.Message), ("document", rows.Document));
            await Insert(
                "insert into communications.letters (id, claim_id, trigger_audit_event_id, recipient_type, recipient_id, recipient_name, channel, template_key, subject, body, created_at, status) "
                + "values (@id, @claim, @audit, 'Claimant', @claimant, 'Trigger Claimant', 'EmailSimulated', 'Approved', 'Subject', 'Body', now(), 'SentSimulated')",
                ("id", rows.Letter), ("claim", rows.Claim), ("audit", rows.AuditEvent), ("claimant", rows.Claimant));
            return rows;
        }
    }
}
