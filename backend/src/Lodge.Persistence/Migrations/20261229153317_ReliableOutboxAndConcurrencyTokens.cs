using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lodge.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261229153317_ReliableOutboxAndConcurrencyTokens : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<uint>(
            name: "xmin",
            table: "payouts",
            type: "xid",
            rowVersion: true,
            nullable: false,
            defaultValue: 0u);

        migrationBuilder.AddColumn<int>(
            name: "attempts",
            table: "outbox_messages",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<DateTime>(
            name: "next_attempt_on_utc",
            table: "outbox_messages",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<uint>(
            name: "xmin",
            table: "bookings",
            type: "xid",
            rowVersion: true,
            nullable: false,
            defaultValue: 0u);

        migrationBuilder.CreateIndex(
            name: "ix_outbox_messages_pending",
            table: "outbox_messages",
            column: "created_on_utc",
            filter: "processed_on_utc IS NULL");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ix_outbox_messages_pending",
            table: "outbox_messages");

        migrationBuilder.DropColumn(
            name: "xmin",
            table: "payouts");

        migrationBuilder.DropColumn(
            name: "attempts",
            table: "outbox_messages");

        migrationBuilder.DropColumn(
            name: "next_attempt_on_utc",
            table: "outbox_messages");

        migrationBuilder.DropColumn(
            name: "xmin",
            table: "bookings");
    }
}
