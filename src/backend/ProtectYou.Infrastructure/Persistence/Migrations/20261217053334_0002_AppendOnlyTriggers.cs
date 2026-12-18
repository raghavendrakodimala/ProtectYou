using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ProtectYou.Infrastructure.Persistence.Migrations;

/// <summary>
/// Append-only enforcement (design.md "Append-only enforcement", HLD-9.7, LD-08).
/// Hand-written, constant SQL only (SEC-13). Row-level triggers only, so the
/// statement-level <c>TRUNCATE</c> used by <c>reseed</c> is not affected.
/// </summary>
public partial class _20261217053334_0002_AppendOnlyTriggers : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            CREATE FUNCTION platform.reject_change() RETURNS trigger
            LANGUAGE plpgsql AS $$
            BEGIN
                RAISE EXCEPTION 'append-only table';
            END;
            $$;
            """);

        // LD-08: a payment row is never deleted; an update may change only the
        // status and confirmation columns, only from Requested, and only to a
        // permitted MVP successor (S2 extends the successors in 0004).
        migrationBuilder.Sql(
            """
            CREATE FUNCTION claims.payments_guard() RETURNS trigger
            LANGUAGE plpgsql AS $$
            BEGIN
                IF TG_OP = 'DELETE' THEN
                    RAISE EXCEPTION 'payments rows are never deleted';
                END IF;
                IF (to_jsonb(NEW) - ARRAY['status', 'confirmed_at', 'reference', 'failure_reason', 'cancel_reason'])
                   IS DISTINCT FROM
                   (to_jsonb(OLD) - ARRAY['status', 'confirmed_at', 'reference', 'failure_reason', 'cancel_reason']) THEN
                    RAISE EXCEPTION 'payment update may change only status and confirmation columns';
                END IF;
                IF OLD.status <> 'Requested' OR NEW.status NOT IN ('Confirmed', 'Failed', 'Cancelled') THEN
                    RAISE EXCEPTION 'payment status change not permitted';
                END IF;
                RETURN NEW;
            END;
            $$;
            """);

        migrationBuilder.Sql(
            """
            CREATE TRIGGER trg_reserve_movements_reject_change BEFORE UPDATE OR DELETE ON claims.reserve_movements
                FOR EACH ROW EXECUTE FUNCTION platform.reject_change();
            CREATE TRIGGER trg_payment_state_changes_reject_change BEFORE UPDATE OR DELETE ON claims.payment_state_changes
                FOR EACH ROW EXECUTE FUNCTION platform.reject_change();
            CREATE TRIGGER trg_file_notes_reject_change BEFORE UPDATE OR DELETE ON claims.file_notes
                FOR EACH ROW EXECUTE FUNCTION platform.reject_change();
            CREATE TRIGGER trg_documents_reject_change BEFORE UPDATE OR DELETE ON documents.documents
                FOR EACH ROW EXECUTE FUNCTION platform.reject_change();
            CREATE TRIGGER trg_messages_reject_change BEFORE UPDATE OR DELETE ON communications.messages
                FOR EACH ROW EXECUTE FUNCTION platform.reject_change();
            CREATE TRIGGER trg_message_attachments_reject_change BEFORE UPDATE OR DELETE ON communications.message_attachments
                FOR EACH ROW EXECUTE FUNCTION platform.reject_change();
            CREATE TRIGGER trg_letters_reject_change BEFORE UPDATE OR DELETE ON communications.letters
                FOR EACH ROW EXECUTE FUNCTION platform.reject_change();
            CREATE TRIGGER trg_audit_events_reject_change BEFORE UPDATE OR DELETE ON audit.audit_events
                FOR EACH ROW EXECUTE FUNCTION platform.reject_change();
            CREATE TRIGGER trg_payments_guard BEFORE UPDATE OR DELETE ON claims.payments
                FOR EACH ROW EXECUTE FUNCTION claims.payments_guard();
            CREATE TRIGGER trg_claims_no_delete BEFORE DELETE ON claims.claims
                FOR EACH ROW EXECUTE FUNCTION platform.reject_change();
            CREATE TRIGGER trg_claimants_reject_change BEFORE UPDATE OR DELETE ON claims.claimants
                FOR EACH ROW EXECUTE FUNCTION platform.reject_change();
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            DROP TRIGGER IF EXISTS trg_claimants_reject_change ON claims.claimants;
            DROP TRIGGER IF EXISTS trg_claims_no_delete ON claims.claims;
            DROP TRIGGER IF EXISTS trg_payments_guard ON claims.payments;
            DROP TRIGGER IF EXISTS trg_audit_events_reject_change ON audit.audit_events;
            DROP TRIGGER IF EXISTS trg_letters_reject_change ON communications.letters;
            DROP TRIGGER IF EXISTS trg_message_attachments_reject_change ON communications.message_attachments;
            DROP TRIGGER IF EXISTS trg_messages_reject_change ON communications.messages;
            DROP TRIGGER IF EXISTS trg_documents_reject_change ON documents.documents;
            DROP TRIGGER IF EXISTS trg_file_notes_reject_change ON claims.file_notes;
            DROP TRIGGER IF EXISTS trg_payment_state_changes_reject_change ON claims.payment_state_changes;
            DROP TRIGGER IF EXISTS trg_reserve_movements_reject_change ON claims.reserve_movements;
            """);

        migrationBuilder.Sql("DROP FUNCTION IF EXISTS claims.payments_guard();");
        migrationBuilder.Sql("DROP FUNCTION IF EXISTS platform.reject_change();");
    }
}
