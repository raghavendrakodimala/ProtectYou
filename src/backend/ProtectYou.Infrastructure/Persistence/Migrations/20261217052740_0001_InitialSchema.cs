using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace ProtectYou.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261217052740_0001_InitialSchema : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema(
            name: "audit");

        migrationBuilder.EnsureSchema(
            name: "claims");

        migrationBuilder.EnsureSchema(
            name: "documents");

        migrationBuilder.EnsureSchema(
            name: "platform");

        migrationBuilder.EnsureSchema(
            name: "communications");

        migrationBuilder.EnsureSchema(
            name: "policy");

        migrationBuilder.EnsureSchema(
            name: "repairer_network");

        migrationBuilder.EnsureSchema(
            name: "identity");

        migrationBuilder.CreateTable(
            name: "policyholders",
            schema: "policy",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "text", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_policyholders", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "repairers",
            schema: "repairer_network",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "text", nullable: false),
                repairer_type = table.Column<string>(type: "text", nullable: false),
                market = table.Column<string>(type: "text", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_repairers", x => x.id);
                table.CheckConstraint("ck_repairers_type", "repairer_type IN ('MotorRepairer', 'PropertyContractor')");
            });

        migrationBuilder.CreateTable(
            name: "users",
            schema: "identity",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                username = table.Column<string>(type: "text", nullable: false),
                display_name = table.Column<string>(type: "text", nullable: false),
                role = table.Column<string>(type: "text", nullable: false),
                password_hash = table.Column<string>(type: "text", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_users", x => x.id);
                table.CheckConstraint("ck_users_role", "role IN ('Adjuster', 'Manager')");
            });

        // Mapping rule M-1 (design.md): expression index EF Core 11 cannot model; not in the model snapshot.
        migrationBuilder.Sql("CREATE UNIQUE INDEX ux_users_username ON identity.users (lower(username));");

        migrationBuilder.CreateTable(
            name: "vendors",
            schema: "repairer_network",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "text", nullable: false),
                vendor_type = table.Column<string>(type: "text", nullable: false),
                market = table.Column<string>(type: "text", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_vendors", x => x.id);
                table.CheckConstraint("ck_vendors_type", "vendor_type IN ('Surveyor', 'Assessor', 'Legal')");
            });

        migrationBuilder.CreateTable(
            name: "policies",
            schema: "policy",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                policy_number = table.Column<string>(type: "text", nullable: false),
                line = table.Column<string>(type: "text", nullable: false),
                market = table.Column<string>(type: "text", nullable: false),
                currency = table.Column<string>(type: "char(3)", nullable: false),
                inception_date = table.Column<DateOnly>(type: "date", nullable: false),
                expiry_date = table.Column<DateOnly>(type: "date", nullable: false),
                cancellation_date = table.Column<DateOnly>(type: "date", nullable: true),
                policyholder_id = table.Column<Guid>(type: "uuid", nullable: false),
                excess_amount = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                property_address = table.Column<string>(type: "text", nullable: true),
                risk_kind = table.Column<string>(type: "text", nullable: false),
                vehicle_make = table.Column<string>(type: "text", nullable: true),
                vehicle_model = table.Column<string>(type: "text", nullable: true),
                vehicle_registration = table.Column<string>(type: "text", nullable: true),
                sum_insured_amount = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_policies", x => x.id);
                table.CheckConstraint("ck_policies_dates", "inception_date <= expiry_date");
                table.CheckConstraint("ck_policies_excess", "excess_amount >= 0");
                table.CheckConstraint("ck_policies_line", "line IN ('Motor', 'Property')");
                table.CheckConstraint("ck_policies_risk", "(line = 'Motor' AND risk_kind = 'Vehicle' AND vehicle_registration IS NOT NULL AND vehicle_make IS NOT NULL AND vehicle_model IS NOT NULL) OR (line = 'Property' AND risk_kind = 'Property' AND property_address IS NOT NULL)");
                table.ForeignKey(
                    name: "fk_policies_policyholders_policyholder_id",
                    column: x => x.policyholder_id,
                    principalSchema: "policy",
                    principalTable: "policyholders",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "idempotency_records",
            schema: "platform",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                idempotency_key = table.Column<string>(type: "text", nullable: false),
                fingerprint_hash = table.Column<string>(type: "text", nullable: false),
                response_status = table.Column<int>(type: "integer", nullable: false),
                claim_id = table.Column<Guid>(type: "uuid", nullable: true),
                claim_number = table.Column<string>(type: "text", nullable: true),
                resource_type = table.Column<string>(type: "text", nullable: true),
                resource_ref = table.Column<string>(type: "text", nullable: true),
                committed_version = table.Column<int>(type: "integer", nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_idempotency_records", x => x.id);
                table.ForeignKey(
                    name: "fk_idempotency_records_users_actor_id",
                    column: x => x.actor_id,
                    principalSchema: "identity",
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "claims",
            schema: "claims",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                claim_number = table.Column<string>(type: "text", nullable: false),
                policy_id = table.Column<Guid>(type: "uuid", nullable: false),
                market = table.Column<string>(type: "text", nullable: false),
                line = table.Column<string>(type: "text", nullable: false),
                currency = table.Column<string>(type: "char(3)", nullable: false),
                status = table.Column<string>(type: "text", nullable: false),
                closure_outcome = table.Column<string>(type: "text", nullable: true),
                decline_reason = table.Column<string>(type: "text", nullable: true),
                customer_explanation = table.Column<string>(type: "text", nullable: true),
                closure_text = table.Column<string>(type: "text", nullable: true),
                duplicate_of_claim_id = table.Column<Guid>(type: "uuid", nullable: true),
                assignee_id = table.Column<Guid>(type: "uuid", nullable: true),
                follow_up_date = table.Column<DateOnly>(type: "date", nullable: true),
                reopen_count = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                reported_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                version = table.Column<int>(type: "integer", nullable: false),
                date_of_loss = table.Column<DateOnly>(type: "date", nullable: false),
                loss_description = table.Column<string>(type: "text", nullable: false),
                loss_location = table.Column<string>(type: "text", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_claims", x => x.id);
                table.CheckConstraint("ck_claims_assignee", "status = 'Lodged' OR assignee_id IS NOT NULL");
                table.CheckConstraint("ck_claims_closure", "(status = 'Closed') = (closure_outcome IS NOT NULL)");
                table.CheckConstraint("ck_claims_declined", "closure_outcome <> 'Declined' OR (decline_reason IS NOT NULL AND customer_explanation IS NOT NULL)");
                table.CheckConstraint("ck_claims_duplicate", "closure_outcome <> 'Duplicate' OR duplicate_of_claim_id IS NOT NULL");
                table.CheckConstraint("ck_claims_follow_up", "status NOT IN ('Lodged', 'Closed') OR follow_up_date IS NULL");
                table.CheckConstraint("ck_claims_loss_date", "date_of_loss <= (reported_at AT TIME ZONE 'UTC')::date");
                table.CheckConstraint("ck_claims_number", "claim_number ~ '^[A-Z]{2}-(MOT|PRP)-[0-9]{6}$'");
                table.CheckConstraint("ck_claims_outcome", "closure_outcome IN ('Settled', 'Declined', 'Withdrawn', 'Duplicate')");
                table.CheckConstraint("ck_claims_reopen", "reopen_count >= 0");
                table.CheckConstraint("ck_claims_status", "status IN ('Lodged', 'InAssessment', 'AwaitingInformation', 'Approved', 'Closed')");
                table.ForeignKey(
                    name: "fk_claims_claims_duplicate_of_claim_id",
                    column: x => x.duplicate_of_claim_id,
                    principalSchema: "claims",
                    principalTable: "claims",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_claims_policies_policy_id",
                    column: x => x.policy_id,
                    principalSchema: "policy",
                    principalTable: "policies",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_claims_users_assignee_id",
                    column: x => x.assignee_id,
                    principalSchema: "identity",
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "audit_events",
            schema: "audit",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                claim_id = table.Column<Guid>(type: "uuid", nullable: false),
                event_type = table.Column<string>(type: "text", nullable: false),
                actor_id = table.Column<Guid>(type: "uuid", nullable: true),
                occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                claim_version = table.Column<int>(type: "integer", nullable: true),
                summary = table.Column<string>(type: "jsonb", nullable: false),
                reason = table.Column<string>(type: "text", nullable: true),
                related_event_id = table.Column<Guid>(type: "uuid", nullable: true),
                sequence = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                linked_entity_id = table.Column<Guid>(type: "uuid", nullable: true),
                linked_entity_type = table.Column<string>(type: "text", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_audit_events", x => x.id);
                table.CheckConstraint("ck_audit_actor", "actor_id IS NOT NULL OR event_type = 'NotificationFailed'");
                table.CheckConstraint("ck_audit_type", "event_type IN ('PickedUp', 'InformationRequested', 'InformationReceived', 'Approved', 'BackToAssessment', 'Closed', 'DuplicateRecorded', 'Reopened', 'TakenOver', 'FollowUpDateSet', 'ReserveSet', 'PaymentRequested', 'PaymentSent', 'PaymentFailed', 'PaymentCancelled', 'FileNoteAdded', 'RepairerMessageSent', 'RepairerReplyLogged', 'DocumentAttached', 'NotificationFailed')");
                table.ForeignKey(
                    name: "fk_audit_events_audit_events_related_event_id",
                    column: x => x.related_event_id,
                    principalSchema: "audit",
                    principalTable: "audit_events",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_audit_events_claims_claim_id",
                    column: x => x.claim_id,
                    principalSchema: "claims",
                    principalTable: "claims",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_audit_events_users_actor_id",
                    column: x => x.actor_id,
                    principalSchema: "identity",
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "claimants",
            schema: "claims",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "text", nullable: false),
                phone = table.Column<string>(type: "text", nullable: false),
                email = table.Column<string>(type: "text", nullable: false),
                address = table.Column<string>(type: "text", nullable: false),
                claim_id = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_claimants", x => x.id);
                table.ForeignKey(
                    name: "fk_claimants_claims_claim_id",
                    column: x => x.claim_id,
                    principalSchema: "claims",
                    principalTable: "claims",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "documents",
            schema: "documents",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                claim_id = table.Column<Guid>(type: "uuid", nullable: false),
                document_type = table.Column<string>(type: "text", nullable: false),
                original_file_name = table.Column<string>(type: "text", nullable: false),
                size_bytes = table.Column<long>(type: "bigint", nullable: false),
                content_type = table.Column<string>(type: "text", nullable: false),
                storage_key = table.Column<string>(type: "text", nullable: false),
                uploaded_by = table.Column<Guid>(type: "uuid", nullable: false),
                uploaded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_documents", x => x.id);
                table.CheckConstraint("ck_doc_content_type", "content_type IN ('application/pdf', 'image/jpeg', 'image/png')");
                table.CheckConstraint("ck_doc_name_len", "char_length(original_file_name) BETWEEN 1 AND 255");
                table.CheckConstraint("ck_doc_size", "size_bytes BETWEEN 1 AND 10485760");
                table.ForeignKey(
                    name: "fk_documents_claims_claim_id",
                    column: x => x.claim_id,
                    principalSchema: "claims",
                    principalTable: "claims",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "file_notes",
            schema: "claims",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                claim_id = table.Column<Guid>(type: "uuid", nullable: false),
                text = table.Column<string>(type: "text", nullable: false),
                author_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_file_notes", x => x.id);
                table.CheckConstraint("ck_notes_len", "char_length(text) BETWEEN 1 AND 4000");
                table.ForeignKey(
                    name: "fk_file_notes_claims_claim_id",
                    column: x => x.claim_id,
                    principalSchema: "claims",
                    principalTable: "claims",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_file_notes_users_author_id",
                    column: x => x.author_id,
                    principalSchema: "identity",
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "messages",
            schema: "communications",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                sequence = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                claim_id = table.Column<Guid>(type: "uuid", nullable: false),
                repairer_id = table.Column<Guid>(type: "uuid", nullable: false),
                direction = table.Column<string>(type: "text", nullable: false),
                text = table.Column<string>(type: "text", nullable: false),
                recorded_by = table.Column<Guid>(type: "uuid", nullable: false),
                occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_messages", x => x.id);
                table.CheckConstraint("ck_msg_direction", "direction IN ('Outbound', 'Inbound')");
                table.CheckConstraint("ck_msg_len", "char_length(text) BETWEEN 1 AND 4000");
                table.ForeignKey(
                    name: "fk_messages_claims_claim_id",
                    column: x => x.claim_id,
                    principalSchema: "claims",
                    principalTable: "claims",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_messages_repairers_repairer_id",
                    column: x => x.repairer_id,
                    principalSchema: "repairer_network",
                    principalTable: "repairers",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "payments",
            schema: "claims",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                payment_number = table.Column<int>(type: "integer", nullable: false),
                cost_type = table.Column<string>(type: "text", nullable: false),
                payee_type = table.Column<string>(type: "text", nullable: false),
                payee_id = table.Column<Guid>(type: "uuid", nullable: false),
                expense_label = table.Column<string>(type: "text", nullable: true),
                status = table.Column<string>(type: "text", nullable: false),
                requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                requested_by = table.Column<Guid>(type: "uuid", nullable: false),
                confirmed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                reference = table.Column<string>(type: "text", nullable: true),
                failure_reason = table.Column<string>(type: "text", nullable: true),
                cancel_reason = table.Column<string>(type: "text", nullable: true),
                retry_of_payment_id = table.Column<Guid>(type: "uuid", nullable: true),
                claim_id = table.Column<Guid>(type: "uuid", nullable: false),
                excess_applied = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                currency = table.Column<string>(type: "char(3)", nullable: false),
                gross_amount = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                net_amount = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_payments", x => x.id);
                table.CheckConstraint("ck_pay_confirmed", "(status = 'Confirmed') = (reference IS NOT NULL AND confirmed_at IS NOT NULL)");
                table.CheckConstraint("ck_pay_excess", "excess_applied >= 0");
                table.CheckConstraint("ck_pay_expense", "cost_type <> 'Expense' OR excess_applied = 0");
                table.CheckConstraint("ck_pay_label", "expense_label IS NULL OR cost_type = 'Expense'");
                table.CheckConstraint("ck_pay_net", "net_amount > 0");
                table.CheckConstraint("ck_pay_payee", "(cost_type = 'Indemnity' AND payee_type IN ('Claimant', 'Repairer')) OR (cost_type = 'Expense' AND payee_type = 'Vendor')");
                table.CheckConstraint("ck_pay_split", "gross_amount = excess_applied + net_amount");
                table.CheckConstraint("ck_pay_status", "status IN ('Requested', 'Confirmed', 'Failed', 'Cancelled')");
                table.ForeignKey(
                    name: "fk_payments_claims_claim_id",
                    column: x => x.claim_id,
                    principalSchema: "claims",
                    principalTable: "claims",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_payments_payments_retry_of_payment_id",
                    column: x => x.retry_of_payment_id,
                    principalSchema: "claims",
                    principalTable: "payments",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_payments_users_requested_by",
                    column: x => x.requested_by,
                    principalSchema: "identity",
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "letters",
            schema: "communications",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                claim_id = table.Column<Guid>(type: "uuid", nullable: false),
                trigger_audit_event_id = table.Column<Guid>(type: "uuid", nullable: false),
                recipient_type = table.Column<string>(type: "text", nullable: false),
                recipient_id = table.Column<Guid>(type: "uuid", nullable: false),
                recipient_name = table.Column<string>(type: "text", nullable: false),
                channel = table.Column<string>(type: "text", nullable: false),
                template_key = table.Column<string>(type: "text", nullable: false),
                subject = table.Column<string>(type: "text", nullable: false),
                body = table.Column<string>(type: "text", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                status = table.Column<string>(type: "text", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_letters", x => x.id);
                table.CheckConstraint("ck_letters_channel", "channel = 'EmailSimulated'");
                table.CheckConstraint("ck_letters_status", "status = 'SentSimulated'");
                table.ForeignKey(
                    name: "fk_letters_audit_events_trigger_audit_event_id",
                    column: x => x.trigger_audit_event_id,
                    principalSchema: "audit",
                    principalTable: "audit_events",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_letters_claims_claim_id",
                    column: x => x.claim_id,
                    principalSchema: "claims",
                    principalTable: "claims",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "reserve_movements",
            schema: "claims",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                cost_type = table.Column<string>(type: "text", nullable: false),
                kind = table.Column<string>(type: "text", nullable: false),
                reason = table.Column<string>(type: "text", nullable: true),
                actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                audit_event_id = table.Column<Guid>(type: "uuid", nullable: false),
                claim_id = table.Column<Guid>(type: "uuid", nullable: false),
                delta_amount = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                currency = table.Column<string>(type: "char(3)", nullable: false),
                resulting_total = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_reserve_movements", x => x.id);
                table.CheckConstraint("ck_rm_cost_type", "cost_type IN ('Indemnity', 'Expense')");
                table.CheckConstraint("ck_rm_kind", "kind IN ('Initial', 'Adjustment', 'Release')");
                table.CheckConstraint("ck_rm_nonzero", "delta_amount <> 0 OR kind = 'Initial'");
                table.CheckConstraint("ck_rm_release", "kind <> 'Release' OR delta_amount < 0");
                table.CheckConstraint("ck_rm_total", "resulting_total >= 0");
                table.ForeignKey(
                    name: "fk_reserve_movements_audit_events_audit_event_id",
                    column: x => x.audit_event_id,
                    principalSchema: "audit",
                    principalTable: "audit_events",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_reserve_movements_claims_claim_id",
                    column: x => x.claim_id,
                    principalSchema: "claims",
                    principalTable: "claims",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "message_attachments",
            schema: "communications",
            columns: table => new
            {
                document_id = table.Column<Guid>(type: "uuid", nullable: false),
                message_id = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_message_attachments", x => new { x.message_id, x.document_id });
                table.ForeignKey(
                    name: "fk_message_attachments_documents_document_id",
                    column: x => x.document_id,
                    principalSchema: "documents",
                    principalTable: "documents",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_message_attachments_messages_message_id",
                    column: x => x.message_id,
                    principalSchema: "communications",
                    principalTable: "messages",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "payment_state_changes",
            schema: "claims",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                from_status = table.Column<string>(type: "text", nullable: true),
                to_status = table.Column<string>(type: "text", nullable: false),
                actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                reason = table.Column<string>(type: "text", nullable: true),
                reference = table.Column<string>(type: "text", nullable: true),
                audit_event_id = table.Column<Guid>(type: "uuid", nullable: false),
                payment_id = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_payment_state_changes", x => x.id);
                table.ForeignKey(
                    name: "fk_payment_state_changes_audit_events_audit_event_id",
                    column: x => x.audit_event_id,
                    principalSchema: "audit",
                    principalTable: "audit_events",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_payment_state_changes_payments_payment_id",
                    column: x => x.payment_id,
                    principalSchema: "claims",
                    principalTable: "payments",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ix_audit_claim_time",
            schema: "audit",
            table: "audit_events",
            columns: new[] { "claim_id", "occurred_at", "sequence" },
            descending: new[] { false, true, true });

        migrationBuilder.CreateIndex(
            name: "ix_audit_claim_type_time",
            schema: "audit",
            table: "audit_events",
            columns: new[] { "claim_id", "event_type", "occurred_at" });

        migrationBuilder.CreateIndex(
            name: "ix_audit_events_actor_id",
            schema: "audit",
            table: "audit_events",
            column: "actor_id");

        migrationBuilder.CreateIndex(
            name: "ix_audit_events_related_event_id",
            schema: "audit",
            table: "audit_events",
            column: "related_event_id");

        migrationBuilder.CreateIndex(
            name: "ux_audit_claim_version",
            schema: "audit",
            table: "audit_events",
            columns: new[] { "claim_id", "claim_version" },
            unique: true,
            filter: "claim_version IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ux_audit_sequence",
            schema: "audit",
            table: "audit_events",
            column: "sequence",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ux_claimants_claim",
            schema: "claims",
            table: "claimants",
            column: "claim_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_claims_assignee_status",
            schema: "claims",
            table: "claims",
            columns: new[] { "assignee_id", "status" });

        migrationBuilder.CreateIndex(
            name: "ix_claims_duplicate_of_claim_id",
            schema: "claims",
            table: "claims",
            column: "duplicate_of_claim_id");

        migrationBuilder.CreateIndex(
            name: "ix_claims_follow_up",
            schema: "claims",
            table: "claims",
            column: "follow_up_date",
            filter: "status <> 'Closed'");

        migrationBuilder.CreateIndex(
            name: "ix_claims_policy",
            schema: "claims",
            table: "claims",
            column: "policy_id");

        migrationBuilder.CreateIndex(
            name: "ix_claims_status_reported",
            schema: "claims",
            table: "claims",
            columns: new[] { "status", "reported_at" });

        migrationBuilder.CreateIndex(
            name: "ux_claims_number",
            schema: "claims",
            table: "claims",
            column: "claim_number",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_documents_claim_time",
            schema: "documents",
            table: "documents",
            columns: new[] { "claim_id", "uploaded_at" });

        migrationBuilder.CreateIndex(
            name: "ux_documents_storage_key",
            schema: "documents",
            table: "documents",
            column: "storage_key",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_file_notes_author_id",
            schema: "claims",
            table: "file_notes",
            column: "author_id");

        migrationBuilder.CreateIndex(
            name: "ix_notes_claim_time",
            schema: "claims",
            table: "file_notes",
            columns: new[] { "claim_id", "created_at" });

        migrationBuilder.CreateIndex(
            name: "ix_idempotency_created",
            schema: "platform",
            table: "idempotency_records",
            column: "created_at");

        migrationBuilder.CreateIndex(
            name: "ux_idempotency_actor_key",
            schema: "platform",
            table: "idempotency_records",
            columns: new[] { "actor_id", "idempotency_key" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_letters_claim_time",
            schema: "communications",
            table: "letters",
            columns: new[] { "claim_id", "created_at" });

        migrationBuilder.CreateIndex(
            name: "ux_letters_event_recipient",
            schema: "communications",
            table: "letters",
            columns: new[] { "trigger_audit_event_id", "recipient_type", "recipient_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_ma_document",
            schema: "communications",
            table: "message_attachments",
            column: "document_id");

        migrationBuilder.CreateIndex(
            name: "ix_messages_repairer_id",
            schema: "communications",
            table: "messages",
            column: "repairer_id");

        migrationBuilder.CreateIndex(
            name: "ix_messages_thread",
            schema: "communications",
            table: "messages",
            columns: new[] { "claim_id", "repairer_id", "occurred_at", "sequence" },
            descending: new[] { false, false, true, true });

        migrationBuilder.CreateIndex(
            name: "ux_messages_sequence",
            schema: "communications",
            table: "messages",
            column: "sequence",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_payment_state_changes_audit_event_id",
            schema: "claims",
            table: "payment_state_changes",
            column: "audit_event_id");

        migrationBuilder.CreateIndex(
            name: "ix_psc_payment_time",
            schema: "claims",
            table: "payment_state_changes",
            columns: new[] { "payment_id", "occurred_at" });

        migrationBuilder.CreateIndex(
            name: "ix_payments_claim",
            schema: "claims",
            table: "payments",
            column: "claim_id");

        migrationBuilder.CreateIndex(
            name: "ix_payments_requested_by",
            schema: "claims",
            table: "payments",
            column: "requested_by");

        migrationBuilder.CreateIndex(
            name: "ix_payments_status_requested",
            schema: "claims",
            table: "payments",
            columns: new[] { "status", "requested_at" });

        migrationBuilder.CreateIndex(
            name: "ux_payments_number",
            schema: "claims",
            table: "payments",
            columns: new[] { "claim_id", "payment_number" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ux_payments_reference",
            schema: "claims",
            table: "payments",
            column: "reference",
            unique: true,
            filter: "reference IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ux_payments_retry_of",
            schema: "claims",
            table: "payments",
            column: "retry_of_payment_id",
            unique: true,
            filter: "retry_of_payment_id IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_policies_policyholder_id",
            schema: "policy",
            table: "policies",
            column: "policyholder_id");

        migrationBuilder.CreateIndex(
            name: "ux_policies_number",
            schema: "policy",
            table: "policies",
            column: "policy_number",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_repairers_market",
            schema: "repairer_network",
            table: "repairers",
            column: "market");

        migrationBuilder.CreateIndex(
            name: "ix_reserve_movements_audit_event_id",
            schema: "claims",
            table: "reserve_movements",
            column: "audit_event_id");

        migrationBuilder.CreateIndex(
            name: "ix_rm_claim_cost_time",
            schema: "claims",
            table: "reserve_movements",
            columns: new[] { "claim_id", "cost_type", "occurred_at" });

        migrationBuilder.CreateIndex(
            name: "ix_vendors_market",
            schema: "repairer_network",
            table: "vendors",
            column: "market");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "claimants",
            schema: "claims");

        migrationBuilder.DropTable(
            name: "file_notes",
            schema: "claims");

        migrationBuilder.DropTable(
            name: "idempotency_records",
            schema: "platform");

        migrationBuilder.DropTable(
            name: "letters",
            schema: "communications");

        migrationBuilder.DropTable(
            name: "message_attachments",
            schema: "communications");

        migrationBuilder.DropTable(
            name: "payment_state_changes",
            schema: "claims");

        migrationBuilder.DropTable(
            name: "reserve_movements",
            schema: "claims");

        migrationBuilder.DropTable(
            name: "vendors",
            schema: "repairer_network");

        migrationBuilder.DropTable(
            name: "documents",
            schema: "documents");

        migrationBuilder.DropTable(
            name: "messages",
            schema: "communications");

        migrationBuilder.DropTable(
            name: "payments",
            schema: "claims");

        migrationBuilder.DropTable(
            name: "audit_events",
            schema: "audit");

        migrationBuilder.DropTable(
            name: "repairers",
            schema: "repairer_network");

        migrationBuilder.DropTable(
            name: "claims",
            schema: "claims");

        migrationBuilder.DropTable(
            name: "policies",
            schema: "policy");

        // Mapping rule M-1 (design.md): drop the hand-written expression index before its table.
        migrationBuilder.Sql("DROP INDEX IF EXISTS identity.ux_users_username;");

        migrationBuilder.DropTable(
            name: "users",
            schema: "identity");

        migrationBuilder.DropTable(
            name: "policyholders",
            schema: "policy");
    }
}
