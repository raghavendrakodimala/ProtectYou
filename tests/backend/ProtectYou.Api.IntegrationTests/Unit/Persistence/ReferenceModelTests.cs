using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;
using ProtectYou.Infrastructure.Persistence;

namespace ProtectYou.Api.IntegrationTests.Unit.Persistence;

/// <summary>
/// The relational model (design-time model, which keeps check constraints) of the reference and claims schemas, built
/// without a database connection (design.md "Mapping rules" M-3 proof (a), M-2, M-4, M-5, M-6; LD-15). T1.04 extends
/// the money assertions to <c>claims.payments</c> and <c>claims.reserve_movements</c>. T1.05 adds the documents,
/// communications, audit and platform schemas (M-10, M-11, M-12) and the ledger rows' audit-event foreign keys.
/// </summary>
public sealed class ReferenceModelTests
{
    [Fact]
    public void Policies_share_currency_with_the_excess_and_give_the_sum_insured_its_own_currency()
    {
        // M-3 F1 (T1.08 blocker B2): currency carries Policy.Currency and Excess.Currency; the optional sum insured has
        // sum_insured_currency, tied to its amount and to currency by ck_policies_sum_insured.
        var table = Table("policy", "policies");

        var currency = Assert.Single(table.Columns, c => c.Name == "currency");
        // char(3) is PostgreSQL's spelling of character(3).
        Assert.Equal("char(3)", currency.StoreType);
        Assert.Equal(3, currency.StoreTypeMapping.Size);
        Assert.False(currency.IsNullable);
        Assert.Equal(2, currency.PropertyMappings.Count);

        var excess = Assert.Single(table.Columns, c => c.Name == "excess_amount");
        Assert.False(excess.IsNullable);
        Assert.Equal("numeric(18,4)", excess.StoreType);

        var sumInsured = Assert.Single(table.Columns, c => c.Name == "sum_insured_amount");
        Assert.True(sumInsured.IsNullable);
        Assert.Equal("numeric(18,4)", sumInsured.StoreType);

        var sumInsuredCurrency = Assert.Single(table.Columns, c => c.Name == "sum_insured_currency");
        Assert.Equal("char(3)", sumInsuredCurrency.StoreType);
        Assert.Equal(3, sumInsuredCurrency.StoreTypeMapping.Size);
        Assert.True(sumInsuredCurrency.IsNullable);
        Assert.Single(sumInsuredCurrency.PropertyMappings);

        var check = Assert.Single(table.CheckConstraints, c => c.Name == "ck_policies_sum_insured");
        Assert.Equal(
            "(sum_insured_amount IS NULL) = (sum_insured_currency IS NULL) AND (sum_insured_currency IS NULL OR sum_insured_currency = currency)",
            check.Sql);
    }

    [Theory]
    [InlineData("identity", "users", new[] { "id", "username", "display_name", "role", "password_hash" })]
    [InlineData("policy", "policyholders", new[] { "id", "name" })]
    [InlineData(
        "policy",
        "policies",
        new[]
        {
            "id", "policy_number", "line", "market", "currency", "inception_date", "expiry_date", "cancellation_date",
            "excess_amount", "sum_insured_amount", "sum_insured_currency", "policyholder_id", "risk_kind", "vehicle_registration",
            "vehicle_make", "vehicle_model", "property_address",
        })]
    [InlineData("repairer_network", "repairers", new[] { "id", "name", "repairer_type", "market" })]
    [InlineData("repairer_network", "vendors", new[] { "id", "name", "vendor_type", "market" })]
    public void Reference_tables_have_exactly_the_designed_snake_case_columns(string schema, string name, string[] columns)
    {
        var table = Table(schema, name);

        Assert.Equal(columns.Order(StringComparer.Ordinal), table.Columns.Select(c => c.Name).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Enums_are_stored_as_text()
    {
        Assert.Equal("text", Column("identity", "users", "role").StoreType);
        Assert.Equal("text", Column("policy", "policies", "line").StoreType);
        Assert.Equal("text", Column("policy", "policies", "risk_kind").StoreType);
        Assert.Equal("text", Column("repairer_network", "repairers", "repairer_type").StoreType);
        Assert.Equal("text", Column("repairer_network", "vendors", "vendor_type").StoreType);
    }

    [Fact]
    public void Constraint_and_index_names_follow_the_design()
    {
        var policies = Table("policy", "policies");

        Assert.Equal("pk_policies", policies.PrimaryKey?.Name);
        Assert.Equal(
            ["ix_policies_policyholder_id", "ux_policies_number"],
            policies.Indexes.Select(i => i.Name).Order(StringComparer.Ordinal));
        Assert.Equal(
            ["fk_policies_policyholders_policyholder_id"],
            policies.ForeignKeyConstraints.Select(f => f.Name));
        Assert.Equal(
            ["ck_policies_dates", "ck_policies_excess", "ck_policies_line", "ck_policies_risk", "ck_policies_sum_insured"],
            policies.CheckConstraints.Select(c => c.Name).Order(StringComparer.Ordinal));
        Assert.Equal(["ck_users_role"], Table("identity", "users").CheckConstraints.Select(c => c.Name));
        Assert.Equal(["ix_repairers_market"], Table("repairer_network", "repairers").Indexes.Select(i => i.Name));
        Assert.Equal(["ix_vendors_market"], Table("repairer_network", "vendors").Indexes.Select(i => i.Name));
    }

    [Theory]
    [InlineData("payments", new[] { "gross_amount", "excess_applied", "net_amount" })]
    [InlineData("reserve_movements", new[] { "delta_amount", "resulting_total" })]
    public void Claims_money_tables_have_one_currency_column_shared_by_the_money_values(string name, string[] amounts)
    {
        var table = Table("claims", name);

        var currency = Assert.Single(table.Columns, c => c.Name == "currency");
        Assert.Equal("char(3)", currency.StoreType);
        Assert.Equal(3, currency.StoreTypeMapping.Size);
        Assert.False(currency.IsNullable);
        Assert.Equal(amounts.Length, currency.PropertyMappings.Count);

        foreach (var amount in amounts)
        {
            var column = Assert.Single(table.Columns, c => c.Name == amount);
            Assert.False(column.IsNullable);
            Assert.Equal("numeric(18,4)", column.StoreType);
        }
    }

    [Fact]
    public void Payment_state_changes_decision_money_shares_one_nullable_currency_column()
    {
        var table = Table("claims", "payment_state_changes");

        var currency = Assert.Single(table.Columns, c => c.Name == "currency");
        Assert.Equal("char(3)", currency.StoreType);
        Assert.Equal(3, currency.StoreTypeMapping.Size);
        Assert.True(currency.IsNullable);
        Assert.Equal(2, currency.PropertyMappings.Count);
        Assert.All(
            ["threshold_in_force_amount", "amount_at_decision"],
            amount =>
            {
                var column = Assert.Single(table.Columns, c => c.Name == amount);
                Assert.True(column.IsNullable);
                Assert.Equal("numeric(18,4)", column.StoreType);
            });
        Assert.Contains(
            table.CheckConstraints,
            c => c.Name == "ck_psc_decision_money"
                && c.Sql == "(currency IS NULL) = (threshold_in_force_amount IS NULL) AND (currency IS NULL) = (amount_at_decision IS NULL)");
    }

    [Theory]
    [InlineData(
        "claims",
        new[]
        {
            "id", "claim_number", "policy_id", "market", "line", "currency", "status", "assignee_id", "follow_up_date",
            "reopen_count", "reported_at", "loss_description", "date_of_loss", "loss_location", "closure_outcome",
            "decline_reason", "customer_explanation", "closure_text", "duplicate_of_claim_id", "version",
        })]
    [InlineData("claimants", new[] { "id", "claim_id", "name", "phone", "email", "address" })]
    [InlineData(
        "reserve_movements",
        new[]
        {
            "id", "claim_id", "cost_type", "kind", "currency", "delta_amount", "resulting_total", "reason", "actor_id",
            "occurred_at", "audit_event_id",
        })]
    [InlineData(
        "payments",
        new[]
        {
            "id", "claim_id", "payment_number", "cost_type", "payee_type", "payee_id", "expense_label", "currency",
            "gross_amount", "excess_applied", "net_amount", "status", "requested_at", "requested_by", "confirmed_at",
            "reference", "failure_reason", "cancel_reason", "retry_of_payment_id", "requires_approval", "approval_trigger",
        })]
    [InlineData(
        "payment_state_changes",
        new[]
        {
            "id", "payment_id", "from_status", "to_status", "actor_id", "occurred_at", "reason", "reference", "audit_event_id",
            "currency", "threshold_in_force_amount", "amount_at_decision",
        })]
    [InlineData("file_notes", new[] { "id", "claim_id", "text", "author_id", "created_at" })]
    public void Claims_tables_have_exactly_the_designed_snake_case_columns(string name, string[] columns)
    {
        var table = Table("claims", name);

        Assert.Equal(columns.Order(StringComparer.Ordinal), table.Columns.Select(c => c.Name).Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("claims", "claim_number", false, "text")]
    [InlineData("claims", "status", false, "text")]
    [InlineData("claims", "line", false, "text")]
    [InlineData("claims", "currency", false, "char(3)")]
    [InlineData("claims", "assignee_id", true, "uuid")]
    [InlineData("claims", "follow_up_date", true, "date")]
    [InlineData("claims", "reported_at", false, "timestamp with time zone")]
    [InlineData("claims", "date_of_loss", false, "date")]
    [InlineData("claims", "loss_description", false, "text")]
    [InlineData("claims", "closure_outcome", true, "text")]
    [InlineData("claims", "decline_reason", true, "text")]
    [InlineData("claims", "customer_explanation", true, "text")]
    [InlineData("claims", "closure_text", true, "text")]
    [InlineData("claims", "duplicate_of_claim_id", true, "uuid")]
    [InlineData("claims", "version", false, "integer")]
    [InlineData("claimants", "claim_id", false, "uuid")]
    [InlineData("reserve_movements", "cost_type", false, "text")]
    [InlineData("reserve_movements", "kind", false, "text")]
    [InlineData("reserve_movements", "reason", true, "text")]
    [InlineData("reserve_movements", "audit_event_id", false, "uuid")]
    [InlineData("payments", "payment_number", false, "integer")]
    [InlineData("payments", "payee_type", false, "text")]
    [InlineData("payments", "expense_label", true, "text")]
    [InlineData("payments", "status", false, "text")]
    [InlineData("payments", "confirmed_at", true, "timestamp with time zone")]
    [InlineData("payments", "reference", true, "text")]
    [InlineData("payments", "retry_of_payment_id", true, "uuid")]
    [InlineData("payments", "requires_approval", false, "boolean")]
    [InlineData("payments", "approval_trigger", true, "text")]
    [InlineData("payment_state_changes", "currency", true, "char(3)")]
    [InlineData("payment_state_changes", "threshold_in_force_amount", true, "numeric(18,4)")]
    [InlineData("payment_state_changes", "amount_at_decision", true, "numeric(18,4)")]
    [InlineData("payment_state_changes", "from_status", true, "text")]
    [InlineData("payment_state_changes", "to_status", false, "text")]
    [InlineData("payment_state_changes", "audit_event_id", false, "uuid")]
    [InlineData("file_notes", "text", false, "text")]
    public void Claims_columns_have_the_designed_type_and_nullability(string table, string column, bool nullable, string storeType)
    {
        var mapped = Column("claims", table, column);

        Assert.Equal(nullable, mapped.IsNullable);
        Assert.Equal(storeType, mapped.StoreType);
    }

    [Fact]
    public void Claim_version_is_the_concurrency_token_and_reopen_count_defaults_to_zero()
    {
        var claims = Table("claims", "claims");

        Assert.All(
            Assert.Single(claims.Columns, c => c.Name == "version").PropertyMappings,
            m => Assert.True(m.Property.IsConcurrencyToken));
        Assert.Equal(0, Assert.Single(claims.Columns, c => c.Name == "reopen_count").DefaultValue);
    }

    [Theory]
    [InlineData(
        "claims",
        new[]
        {
            "ck_claims_assignee", "ck_claims_closure", "ck_claims_declined", "ck_claims_duplicate", "ck_claims_follow_up",
            "ck_claims_loss_date", "ck_claims_number", "ck_claims_outcome", "ck_claims_reopen", "ck_claims_status",
        })]
    [InlineData("claimants", new string[0])]
    [InlineData(
        "reserve_movements",
        new[] { "ck_rm_cost_type", "ck_rm_kind", "ck_rm_nonzero", "ck_rm_release", "ck_rm_total" })]
    [InlineData(
        "payments",
        new[]
        {
            "ck_pay_confirmed", "ck_pay_excess", "ck_pay_expense", "ck_pay_label", "ck_pay_net", "ck_pay_payee",
            "ck_pay_split", "ck_pay_status",
        })]
    [InlineData("payment_state_changes", new[] { "ck_psc_decision_money" })]
    [InlineData("file_notes", new[] { "ck_notes_len" })]
    public void Claims_checks_are_exactly_the_designed_ones(string name, string[] checks)
    {
        Assert.Equal(checks, Table("claims", name).CheckConstraints.Select(c => c.Name).Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData(
        "claims",
        new[]
        {
            "ix_claims_assignee_status", "ix_claims_duplicate_of_claim_id", "ix_claims_follow_up", "ix_claims_policy",
            "ix_claims_status_reported", "ux_claims_number",
        })]
    [InlineData("claimants", new[] { "ux_claimants_claim" })]
    [InlineData("reserve_movements", new[] { "ix_reserve_movements_audit_event_id", "ix_rm_claim_cost_time" })]
    [InlineData(
        "payments",
        new[]
        {
            "ix_payments_awaiting_approval", "ix_payments_claim", "ix_payments_requested_by", "ix_payments_status_requested",
            "ux_payments_number", "ux_payments_reference", "ux_payments_retry_of",
        })]
    [InlineData("payment_state_changes", new[] { "ix_payment_state_changes_audit_event_id", "ix_psc_payment_time" })]
    [InlineData("file_notes", new[] { "ix_file_notes_author_id", "ix_notes_claim_time" })]
    public void Claims_indexes_are_the_designed_ones_plus_convention_foreign_key_indexes(string name, string[] indexes)
    {
        Assert.Equal(indexes, Table("claims", name).Indexes.Select(i => i.Name).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Claims_index_shapes_follow_the_design()
    {
        var claims = Table("claims", "claims");
        AssertIndex(claims, "ux_claims_number", unique: true, filter: null, "claim_number");
        AssertIndex(claims, "ix_claims_assignee_status", unique: false, filter: null, "assignee_id", "status");
        AssertIndex(claims, "ix_claims_status_reported", unique: false, filter: null, "status", "reported_at");
        AssertIndex(claims, "ix_claims_follow_up", unique: false, filter: "status <> 'Closed'", "follow_up_date");
        AssertIndex(claims, "ix_claims_policy", unique: false, filter: null, "policy_id");

        AssertIndex(Table("claims", "claimants"), "ux_claimants_claim", unique: true, filter: null, "claim_id");
        AssertIndex(
            Table("claims", "reserve_movements"),
            "ix_rm_claim_cost_time",
            unique: false,
            filter: null,
            "claim_id",
            "cost_type",
            "occurred_at");

        var payments = Table("claims", "payments");
        AssertIndex(payments, "ux_payments_number", unique: true, filter: null, "claim_id", "payment_number");
        AssertIndex(payments, "ux_payments_reference", unique: true, filter: "reference IS NOT NULL", "reference");
        AssertIndex(
            payments,
            "ux_payments_retry_of",
            unique: true,
            filter: "retry_of_payment_id IS NOT NULL",
            "retry_of_payment_id");
        AssertIndex(payments, "ix_payments_status_requested", unique: false, filter: null, "status", "requested_at");
        AssertIndex(payments, "ix_payments_claim", unique: false, filter: null, "claim_id");
        AssertIndex(
            payments,
            "ix_payments_awaiting_approval",
            unique: false,
            filter: "status = 'Requested' AND requires_approval",
            "requested_at");

        AssertIndex(
            Table("claims", "payment_state_changes"),
            "ix_psc_payment_time",
            unique: false,
            filter: null,
            "payment_id",
            "occurred_at");
        AssertIndex(Table("claims", "file_notes"), "ix_notes_claim_time", unique: false, filter: null, "claim_id", "created_at");
    }

    [Theory]
    [InlineData(
        "claims",
        new[]
        {
            "assignee_id>identity.users", "duplicate_of_claim_id>claims.claims", "policy_id>policy.policies",
        })]
    [InlineData("claimants", new[] { "claim_id>claims.claims" })]
    [InlineData("reserve_movements", new[] { "audit_event_id>audit.audit_events", "claim_id>claims.claims" })]
    [InlineData(
        "payments",
        new[] { "claim_id>claims.claims", "requested_by>identity.users", "retry_of_payment_id>claims.payments" })]
    [InlineData("payment_state_changes", new[] { "audit_event_id>audit.audit_events", "payment_id>claims.payments" })]
    [InlineData("file_notes", new[] { "author_id>identity.users", "claim_id>claims.claims" })]
    public void Claims_foreign_keys_are_the_designed_ones_and_restrict_delete(string name, string[] foreignKeys)
    {
        var table = Table("claims", name);

        Assert.Equal(
            foreignKeys,
            table.ForeignKeyConstraints
                .Select(f => $"{string.Join(",", f.Columns.Select(c => c.Name))}>{f.PrincipalTable.Schema}.{f.PrincipalTable.Name}")
                .Order(StringComparer.Ordinal));
        Assert.All(table.ForeignKeyConstraints, f => Assert.Equal(ReferentialAction.Restrict, f.OnDeleteAction));
    }

    [Theory]
    [InlineData("reserve_movements")]
    [InlineData("payment_state_changes")]
    public void Ledger_rows_reference_their_audit_event_and_restrict_delete(string name)
    {
        var table = Table("claims", name);

        var foreignKey = Assert.Single(table.ForeignKeyConstraints, f => f.PrincipalTable.Name == "audit_events");
        Assert.Equal("audit", foreignKey.PrincipalTable.Schema);
        Assert.Equal(["audit_event_id"], foreignKey.Columns.Select(c => c.Name));
        Assert.Equal(ReferentialAction.Restrict, foreignKey.OnDeleteAction);
        Assert.Contains(table.Indexes, i => i.Name == $"ix_{name}_audit_event_id");
    }

    [Fact]
    public void The_model_has_the_seventeen_mvp_tables_in_eight_schemas()
    {
        var tables = Model().GetRelationalModel().Tables.ToList();

        Assert.Equal(17, tables.Count);
        Assert.Equal(
            ["audit", "claims", "communications", "documents", "identity", "platform", "policy", "repairer_network"],
            tables.Select(t => t.Schema!).Distinct().Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData(
        "documents",
        "documents",
        new[]
        {
            "id", "claim_id", "document_type", "original_file_name", "size_bytes", "content_type", "storage_key",
            "uploaded_by", "uploaded_at",
        })]
    [InlineData(
        "communications",
        "messages",
        new[] { "id", "sequence", "claim_id", "recipient_type", "repairer_id", "subject", "direction", "text", "recorded_by", "occurred_at" })]
    [InlineData("communications", "message_attachments", new[] { "message_id", "document_id" })]
    [InlineData(
        "communications",
        "letters",
        new[]
        {
            "id", "claim_id", "trigger_audit_event_id", "recipient_type", "recipient_id", "recipient_name", "channel",
            "template_key", "subject", "body", "created_at", "status",
        })]
    [InlineData(
        "audit",
        "audit_events",
        new[]
        {
            "id", "sequence", "claim_id", "event_type", "actor_id", "occurred_at", "claim_version", "summary", "reason",
            "linked_entity_type", "linked_entity_id", "related_event_id",
        })]
    [InlineData(
        "platform",
        "idempotency_records",
        new[]
        {
            "id", "actor_id", "idempotency_key", "fingerprint_hash", "response_status", "claim_id", "claim_number",
            "resource_type", "resource_ref", "committed_version", "created_at",
        })]
    public void Append_and_platform_tables_have_exactly_the_designed_snake_case_columns(string schema, string name, string[] columns)
    {
        var table = Table(schema, name);

        Assert.Equal(columns.Order(StringComparer.Ordinal), table.Columns.Select(c => c.Name).Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("documents", "documents", "document_type", false, "text")]
    [InlineData("documents", "documents", "original_file_name", false, "text")]
    [InlineData("documents", "documents", "size_bytes", false, "bigint")]
    [InlineData("documents", "documents", "content_type", false, "text")]
    [InlineData("documents", "documents", "storage_key", false, "text")]
    [InlineData("documents", "documents", "uploaded_by", false, "uuid")]
    [InlineData("documents", "documents", "uploaded_at", false, "timestamp with time zone")]
    [InlineData("communications", "messages", "sequence", false, "bigint")]
    [InlineData("communications", "messages", "recipient_type", false, "text")]
    [InlineData("communications", "messages", "repairer_id", true, "uuid")]
    [InlineData("communications", "messages", "subject", true, "text")]
    [InlineData("communications", "messages", "direction", false, "text")]
    [InlineData("communications", "messages", "text", false, "text")]
    [InlineData("communications", "messages", "recorded_by", false, "uuid")]
    [InlineData("communications", "messages", "occurred_at", false, "timestamp with time zone")]
    [InlineData("communications", "message_attachments", "message_id", false, "uuid")]
    [InlineData("communications", "message_attachments", "document_id", false, "uuid")]
    [InlineData("communications", "letters", "trigger_audit_event_id", false, "uuid")]
    [InlineData("communications", "letters", "recipient_type", false, "text")]
    [InlineData("communications", "letters", "recipient_id", false, "uuid")]
    [InlineData("communications", "letters", "recipient_name", false, "text")]
    [InlineData("communications", "letters", "channel", false, "text")]
    [InlineData("communications", "letters", "template_key", false, "text")]
    [InlineData("communications", "letters", "subject", false, "text")]
    [InlineData("communications", "letters", "body", false, "text")]
    [InlineData("communications", "letters", "created_at", false, "timestamp with time zone")]
    [InlineData("communications", "letters", "status", false, "text")]
    [InlineData("audit", "audit_events", "sequence", false, "bigint")]
    [InlineData("audit", "audit_events", "claim_id", false, "uuid")]
    [InlineData("audit", "audit_events", "event_type", false, "text")]
    [InlineData("audit", "audit_events", "actor_id", true, "uuid")]
    [InlineData("audit", "audit_events", "occurred_at", false, "timestamp with time zone")]
    [InlineData("audit", "audit_events", "claim_version", true, "integer")]
    [InlineData("audit", "audit_events", "summary", false, "jsonb")]
    [InlineData("audit", "audit_events", "reason", true, "text")]
    [InlineData("audit", "audit_events", "linked_entity_type", true, "text")]
    [InlineData("audit", "audit_events", "linked_entity_id", true, "uuid")]
    [InlineData("audit", "audit_events", "related_event_id", true, "uuid")]
    [InlineData("platform", "idempotency_records", "actor_id", false, "uuid")]
    [InlineData("platform", "idempotency_records", "idempotency_key", false, "text")]
    [InlineData("platform", "idempotency_records", "fingerprint_hash", false, "text")]
    [InlineData("platform", "idempotency_records", "response_status", false, "integer")]
    [InlineData("platform", "idempotency_records", "claim_id", true, "uuid")]
    [InlineData("platform", "idempotency_records", "claim_number", true, "text")]
    [InlineData("platform", "idempotency_records", "resource_type", true, "text")]
    [InlineData("platform", "idempotency_records", "resource_ref", true, "text")]
    [InlineData("platform", "idempotency_records", "committed_version", true, "integer")]
    [InlineData("platform", "idempotency_records", "created_at", false, "timestamp with time zone")]
    public void Append_and_platform_columns_have_the_designed_type_and_nullability(
        string schema,
        string table,
        string column,
        bool nullable,
        string storeType)
    {
        var mapped = Column(schema, table, column);

        Assert.Equal(nullable, mapped.IsNullable);
        Assert.Equal(storeType, mapped.StoreType);
    }

    [Theory]
    [InlineData("communications", "messages")]
    [InlineData("audit", "audit_events")]
    public void Sequences_are_always_generated_identity_columns(string schema, string name)
    {
        var sequence = Column(schema, name, "sequence");

        Assert.All(
            sequence.PropertyMappings,
            m => Assert.Equal(NpgsqlValueGenerationStrategy.IdentityAlwaysColumn, m.Property.GetValueGenerationStrategy()));
    }

    [Fact]
    public void The_audit_sequence_is_a_shadow_property()
    {
        var property = Assert.Single(Column("audit", "audit_events", "sequence").PropertyMappings).Property;

        Assert.True(property.IsShadowProperty());
    }

    [Theory]
    [InlineData("documents", "documents", new[] { "ck_doc_content_type", "ck_doc_name_len", "ck_doc_size" })]
    [InlineData("communications", "messages", new[] { "ck_msg_direction", "ck_msg_len", "ck_msg_recipient" })]
    [InlineData("communications", "message_attachments", new string[0])]
    [InlineData("communications", "letters", new[] { "ck_letters_channel", "ck_letters_status" })]
    [InlineData("audit", "audit_events", new[] { "ck_audit_actor", "ck_audit_type" })]
    [InlineData("platform", "idempotency_records", new string[0])]
    public void Append_and_platform_checks_are_exactly_the_designed_ones(string schema, string name, string[] checks)
    {
        Assert.Equal(checks, Table(schema, name).CheckConstraints.Select(c => c.Name).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Append_check_sql_follows_the_design()
    {
        Assert.Equal("size_bytes BETWEEN 1 AND 10485760", Check("documents", "documents", "ck_doc_size"));
        Assert.Equal("char_length(original_file_name) BETWEEN 1 AND 255", Check("documents", "documents", "ck_doc_name_len"));
        Assert.Equal(
            "content_type IN ('application/pdf', 'image/jpeg', 'image/png')",
            Check("documents", "documents", "ck_doc_content_type"));
        Assert.Equal("direction IN ('Outbound', 'Inbound')", Check("communications", "messages", "ck_msg_direction"));
        Assert.Equal("char_length(text) BETWEEN 1 AND 4000", Check("communications", "messages", "ck_msg_len"));
        Assert.Equal(
            "(recipient_type = 'Repairer' AND repairer_id IS NOT NULL) OR (recipient_type = 'Claimant' AND repairer_id IS NULL)",
            Check("communications", "messages", "ck_msg_recipient"));
        Assert.Equal("channel = 'EmailSimulated'", Check("communications", "letters", "ck_letters_channel"));
        Assert.Equal("status = 'SentSimulated'", Check("communications", "letters", "ck_letters_status"));
        Assert.Equal(
            "actor_id IS NOT NULL OR event_type = 'NotificationFailed'",
            Check("audit", "audit_events", "ck_audit_actor"));

        // The MVP event types (LLD-2.10), exactly the members of AuditEventType.
        var auditType = Check("audit", "audit_events", "ck_audit_type");
        foreach (var type in Enum.GetNames<ProtectYou.Domain.Audit.AuditEventType>())
        {
            Assert.Contains($"'{type}'", auditType, StringComparison.Ordinal);
        }

        Assert.Equal(Enum.GetNames<ProtectYou.Domain.Audit.AuditEventType>().Length, auditType.Count(c => c == '\'') / 2);
    }

    [Theory]
    [InlineData("documents", "documents", new[] { "ix_documents_claim_time", "ux_documents_storage_key" })]
    [InlineData("communications", "messages", new[] { "ix_messages_repairer_id", "ix_messages_thread", "ux_messages_sequence" })]
    [InlineData("communications", "message_attachments", new[] { "ix_ma_document" })]
    [InlineData("communications", "letters", new[] { "ix_letters_claim_time", "ux_letters_event_recipient" })]
    [InlineData(
        "audit",
        "audit_events",
        new[]
        {
            "ix_audit_claim_time", "ix_audit_claim_type_time", "ix_audit_events_actor_id",
            "ix_audit_events_related_event_id", "ux_audit_claim_version", "ux_audit_sequence",
        })]
    [InlineData("platform", "idempotency_records", new[] { "ix_idempotency_created", "ux_idempotency_actor_key" })]
    public void Append_and_platform_indexes_are_the_designed_ones_plus_convention_foreign_key_indexes(
        string schema,
        string name,
        string[] indexes)
    {
        Assert.Equal(indexes, Table(schema, name).Indexes.Select(i => i.Name).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Append_and_platform_index_shapes_follow_the_design()
    {
        var documents = Table("documents", "documents");
        AssertIndex(documents, "ux_documents_storage_key", unique: true, filter: null, "storage_key");
        AssertIndex(documents, "ix_documents_claim_time", unique: false, filter: null, "claim_id", "uploaded_at");

        var messages = Table("communications", "messages");
        AssertIndex(messages, "ux_messages_sequence", unique: true, filter: null, "sequence");
        AssertIndex(
            messages,
            "ix_messages_thread",
            unique: false,
            filter: null,
            "claim_id",
            "repairer_id",
            "occurred_at",
            "sequence");
        AssertDescending(messages, "ix_messages_thread", false, false, true, true);

        AssertIndex(Table("communications", "message_attachments"), "ix_ma_document", unique: false, filter: null, "document_id");

        var letters = Table("communications", "letters");
        AssertIndex(
            letters,
            "ux_letters_event_recipient",
            unique: true,
            filter: null,
            "trigger_audit_event_id",
            "recipient_type",
            "recipient_id");
        AssertIndex(letters, "ix_letters_claim_time", unique: false, filter: null, "claim_id", "created_at");

        var audit = Table("audit", "audit_events");
        AssertIndex(audit, "ux_audit_sequence", unique: true, filter: null, "sequence");
        AssertIndex(audit, "ix_audit_claim_time", unique: false, filter: null, "claim_id", "occurred_at", "sequence");
        AssertDescending(audit, "ix_audit_claim_time", false, true, true);
        AssertIndex(audit, "ix_audit_claim_type_time", unique: false, filter: null, "claim_id", "event_type", "occurred_at");
        AssertIndex(
            audit,
            "ux_audit_claim_version",
            unique: true,
            filter: "claim_version IS NOT NULL",
            "claim_id",
            "claim_version");

        var idempotency = Table("platform", "idempotency_records");
        AssertIndex(idempotency, "ux_idempotency_actor_key", unique: true, filter: null, "actor_id", "idempotency_key");
        AssertIndex(idempotency, "ix_idempotency_created", unique: false, filter: null, "created_at");
    }

    [Fact]
    public void Message_attachments_are_keyed_by_message_and_document()
    {
        var table = Table("communications", "message_attachments");

        Assert.Equal("pk_message_attachments", table.PrimaryKey?.Name);
        Assert.Equal(["message_id", "document_id"], table.PrimaryKey!.Columns.Select(c => c.Name));
    }

    [Theory]
    [InlineData("documents", "documents", new[] { "claim_id>claims.claims" })]
    [InlineData("communications", "messages", new[] { "claim_id>claims.claims", "repairer_id>repairer_network.repairers" })]
    [InlineData(
        "communications",
        "letters",
        new[] { "claim_id>claims.claims", "trigger_audit_event_id>audit.audit_events" })]
    [InlineData(
        "audit",
        "audit_events",
        new[] { "actor_id>identity.users", "claim_id>claims.claims", "related_event_id>audit.audit_events" })]
    [InlineData("platform", "idempotency_records", new[] { "actor_id>identity.users" })]
    public void Append_and_platform_foreign_keys_are_the_designed_ones_and_restrict_delete(
        string schema,
        string name,
        string[] foreignKeys)
    {
        var table = Table(schema, name);

        Assert.Equal(foreignKeys, ForeignKeys(table));
        Assert.All(table.ForeignKeyConstraints, f => Assert.Equal(ReferentialAction.Restrict, f.OnDeleteAction));
    }

    [Fact]
    public void Message_attachment_foreign_keys_restrict_the_document_and_cascade_only_the_ownership()
    {
        var table = Table("communications", "message_attachments");

        Assert.Equal(
            ["document_id>documents.documents", "message_id>communications.messages"],
            ForeignKeys(table));
        var document = Assert.Single(table.ForeignKeyConstraints, f => f.PrincipalTable.Name == "documents");
        Assert.Equal(ReferentialAction.Restrict, document.OnDeleteAction);

        // M-11: the ownership FK is EF's cascade, the one accepted exception to RESTRICT.
        var ownership = Assert.Single(table.ForeignKeyConstraints, f => f.PrincipalTable.Name == "messages");
        Assert.Equal("fk_message_attachments_messages_message_id", ownership.Name);
        Assert.Equal(ReferentialAction.Cascade, ownership.OnDeleteAction);
    }

    private static void AssertIndex(ITable table, string name, bool unique, string? filter, params string[] columns)
    {
        var index = Assert.Single(table.Indexes, i => i.Name == name);
        Assert.Equal(unique, index.IsUnique);
        Assert.Equal(filter, index.Filter);
        Assert.Equal(columns, index.Columns.Select(c => c.Name));
    }

    private static IColumn Column(string schema, string table, string column) =>
        Assert.Single(Table(schema, table).Columns, c => c.Name == column);

    private static void AssertDescending(ITable table, string name, params bool[] descending)
    {
        var index = Assert.Single(table.Indexes, i => i.Name == name);
        Assert.Equal(descending, index.IsDescending);
    }

    private static string Check(string schema, string table, string name) =>
        Assert.Single(Table(schema, table).CheckConstraints, c => c.Name == name).Sql;

    private static string[] ForeignKeys(ITable table) =>
        table.ForeignKeyConstraints
            .Select(f => $"{string.Join(",", f.Columns.Select(c => c.Name))}>{f.PrincipalTable.Schema}.{f.PrincipalTable.Name}")
            .Order(StringComparer.Ordinal)
            .ToArray();

    private static ITable Table(string schema, string name)
    {
        var table = Model().GetRelationalModel().FindTable(name, schema);
        Assert.NotNull(table);
        return table;
    }

    private static IModel Model()
    {
        var options = new DbContextOptionsBuilder<WorkbenchDbContext>().UseNpgsql().Options;
        using var context = new WorkbenchDbContext(options);
        return context.GetService<IDesignTimeModel>().Model;
    }
}
