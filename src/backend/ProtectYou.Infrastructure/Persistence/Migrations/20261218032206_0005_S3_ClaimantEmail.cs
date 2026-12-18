using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ProtectYou.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261218032206_0005_S3_ClaimantEmail : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "ck_audit_type",
            schema: "audit",
            table: "audit_events");

        migrationBuilder.AlterColumn<Guid>(
            name: "repairer_id",
            schema: "communications",
            table: "messages",
            type: "uuid",
            nullable: true,
            oldClrType: typeof(Guid),
            oldType: "uuid");

        migrationBuilder.AddColumn<string>(
            name: "recipient_type",
            schema: "communications",
            table: "messages",
            type: "text",
            nullable: false,
            defaultValue: "Repairer");

        migrationBuilder.AddColumn<string>(
            name: "subject",
            schema: "communications",
            table: "messages",
            type: "text",
            nullable: true);

        migrationBuilder.AddCheckConstraint(
            name: "ck_msg_recipient",
            schema: "communications",
            table: "messages",
            sql: "(recipient_type = 'Repairer' AND repairer_id IS NOT NULL) OR (recipient_type = 'Claimant' AND repairer_id IS NULL)");

        migrationBuilder.AddCheckConstraint(
            name: "ck_audit_type",
            schema: "audit",
            table: "audit_events",
            sql: "event_type IN ('PickedUp', 'InformationRequested', 'InformationReceived', 'Approved', 'BackToAssessment', 'Closed', 'DuplicateRecorded', 'Reopened', 'TakenOver', 'FollowUpDateSet', 'ReserveSet', 'PaymentRequested', 'PaymentSent', 'PaymentFailed', 'PaymentCancelled', 'FileNoteAdded', 'RepairerMessageSent', 'RepairerReplyLogged', 'DocumentAttached', 'NotificationFailed', 'PaymentAuthorised', 'PaymentRejected', 'ClaimantEmailSent')");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "ck_msg_recipient",
            schema: "communications",
            table: "messages");

        migrationBuilder.DropCheckConstraint(
            name: "ck_audit_type",
            schema: "audit",
            table: "audit_events");

        migrationBuilder.DropColumn(
            name: "recipient_type",
            schema: "communications",
            table: "messages");

        migrationBuilder.DropColumn(
            name: "subject",
            schema: "communications",
            table: "messages");

        migrationBuilder.AlterColumn<Guid>(
            name: "repairer_id",
            schema: "communications",
            table: "messages",
            type: "uuid",
            nullable: false,
            defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
            oldClrType: typeof(Guid),
            oldType: "uuid",
            oldNullable: true);

        migrationBuilder.AddCheckConstraint(
            name: "ck_audit_type",
            schema: "audit",
            table: "audit_events",
            sql: "event_type IN ('PickedUp', 'InformationRequested', 'InformationReceived', 'Approved', 'BackToAssessment', 'Closed', 'DuplicateRecorded', 'Reopened', 'TakenOver', 'FollowUpDateSet', 'ReserveSet', 'PaymentRequested', 'PaymentSent', 'PaymentFailed', 'PaymentCancelled', 'FileNoteAdded', 'RepairerMessageSent', 'RepairerReplyLogged', 'DocumentAttached', 'NotificationFailed', 'PaymentAuthorised', 'PaymentRejected')");
    }
}
