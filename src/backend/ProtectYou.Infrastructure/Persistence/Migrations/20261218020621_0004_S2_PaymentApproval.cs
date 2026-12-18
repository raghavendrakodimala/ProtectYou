using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ProtectYou.Infrastructure.Persistence.Migrations;

/// <summary>
/// Stretch 2, payment approval (design.md "Migration plan" row 0004): the approval columns and decision money, the new
/// payment statuses and audit event types, the awaiting-approval index, and the successors of
/// <c>claims.payments_guard()</c>. The guard function is hand-written, constant SQL only (SEC-13); it keeps the three
/// messages of <c>0002</c> (code audit T1.07 item 3).
/// </summary>
public partial class _20261218020621_0004_S2_PaymentApproval : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "ck_pay_status",
            schema: "claims",
            table: "payments");

        migrationBuilder.DropCheckConstraint(
            name: "ck_audit_type",
            schema: "audit",
            table: "audit_events");

        migrationBuilder.AddColumn<string>(
            name: "approval_trigger",
            schema: "claims",
            table: "payments",
            type: "text",
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "requires_approval",
            schema: "claims",
            table: "payments",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<decimal>(
            name: "amount_at_decision",
            schema: "claims",
            table: "payment_state_changes",
            type: "numeric(18,4)",
            precision: 18,
            scale: 4,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "currency",
            schema: "claims",
            table: "payment_state_changes",
            type: "char(3)",
            nullable: true);

        migrationBuilder.AddColumn<decimal>(
            name: "threshold_in_force_amount",
            schema: "claims",
            table: "payment_state_changes",
            type: "numeric(18,4)",
            precision: 18,
            scale: 4,
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "ix_payments_awaiting_approval",
            schema: "claims",
            table: "payments",
            column: "requested_at",
            filter: "status = 'Requested' AND requires_approval");

        migrationBuilder.AddCheckConstraint(
            name: "ck_pay_status",
            schema: "claims",
            table: "payments",
            sql: "status IN ('Requested', 'Confirmed', 'Failed', 'Cancelled', 'Authorised', 'Rejected')");

        migrationBuilder.AddCheckConstraint(
            name: "ck_psc_decision_money",
            schema: "claims",
            table: "payment_state_changes",
            sql: "(currency IS NULL) = (threshold_in_force_amount IS NULL) AND (currency IS NULL) = (amount_at_decision IS NULL)");

        migrationBuilder.AddCheckConstraint(
            name: "ck_audit_type",
            schema: "audit",
            table: "audit_events",
            sql: "event_type IN ('PickedUp', 'InformationRequested', 'InformationReceived', 'Approved', 'BackToAssessment', 'Closed', 'DuplicateRecorded', 'Reopened', 'TakenOver', 'FollowUpDateSet', 'ReserveSet', 'PaymentRequested', 'PaymentSent', 'PaymentFailed', 'PaymentCancelled', 'FileNoteAdded', 'RepairerMessageSent', 'RepairerReplyLogged', 'DocumentAttached', 'NotificationFailed', 'PaymentAuthorised', 'PaymentRejected')");

        // LD-08: a payment row is never deleted; an update changes only the status and confirmation columns, from
        // Requested (awaiting approval only to Authorised, Rejected or Cancelled; otherwise to Confirmed, Failed or
        // Cancelled) or from Authorised (to Confirmed, Failed or Cancelled).
        migrationBuilder.Sql(
            """
            CREATE OR REPLACE FUNCTION claims.payments_guard() RETURNS trigger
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
                IF NOT (
                    (OLD.status = 'Requested' AND NOT OLD.requires_approval AND NEW.status IN ('Confirmed', 'Failed', 'Cancelled'))
                    OR (OLD.status = 'Requested' AND OLD.requires_approval AND NEW.status IN ('Authorised', 'Rejected', 'Cancelled'))
                    OR (OLD.status = 'Authorised' AND NEW.status IN ('Confirmed', 'Failed', 'Cancelled'))
                ) THEN
                    RAISE EXCEPTION 'payment status change not permitted';
                END IF;
                RETURN NEW;
            END;
            $$;
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // The 0002 guard first: the 0004 body reads requires_approval, which this Down drops.
        migrationBuilder.Sql(
            """
            CREATE OR REPLACE FUNCTION claims.payments_guard() RETURNS trigger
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

        migrationBuilder.DropIndex(
            name: "ix_payments_awaiting_approval",
            schema: "claims",
            table: "payments");

        migrationBuilder.DropCheckConstraint(
            name: "ck_pay_status",
            schema: "claims",
            table: "payments");

        migrationBuilder.DropCheckConstraint(
            name: "ck_psc_decision_money",
            schema: "claims",
            table: "payment_state_changes");

        migrationBuilder.DropCheckConstraint(
            name: "ck_audit_type",
            schema: "audit",
            table: "audit_events");

        migrationBuilder.DropColumn(
            name: "approval_trigger",
            schema: "claims",
            table: "payments");

        migrationBuilder.DropColumn(
            name: "requires_approval",
            schema: "claims",
            table: "payments");

        migrationBuilder.DropColumn(
            name: "amount_at_decision",
            schema: "claims",
            table: "payment_state_changes");

        migrationBuilder.DropColumn(
            name: "currency",
            schema: "claims",
            table: "payment_state_changes");

        migrationBuilder.DropColumn(
            name: "threshold_in_force_amount",
            schema: "claims",
            table: "payment_state_changes");

        migrationBuilder.AddCheckConstraint(
            name: "ck_pay_status",
            schema: "claims",
            table: "payments",
            sql: "status IN ('Requested', 'Confirmed', 'Failed', 'Cancelled')");

        migrationBuilder.AddCheckConstraint(
            name: "ck_audit_type",
            schema: "audit",
            table: "audit_events",
            sql: "event_type IN ('PickedUp', 'InformationRequested', 'InformationReceived', 'Approved', 'BackToAssessment', 'Closed', 'DuplicateRecorded', 'Reopened', 'TakenOver', 'FollowUpDateSet', 'ReserveSet', 'PaymentRequested', 'PaymentSent', 'PaymentFailed', 'PaymentCancelled', 'FileNoteAdded', 'RepairerMessageSent', 'RepairerReplyLogged', 'DocumentAttached', 'NotificationFailed')");
    }
}
