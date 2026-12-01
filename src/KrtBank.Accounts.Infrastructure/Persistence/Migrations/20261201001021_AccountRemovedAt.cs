using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KrtBank.Accounts.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AccountRemovedAt : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "removed_at",
                schema: "accounts",
                table: "accounts",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "removed_at",
                schema: "accounts",
                table: "accounts");
        }
    }
}
