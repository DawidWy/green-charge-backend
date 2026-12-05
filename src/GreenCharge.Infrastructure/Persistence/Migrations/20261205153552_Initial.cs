using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace GreenCharge.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Initial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // btree_gist lets a GiST index combine "charger_id WITH =" with a range overlap in one EXCLUDE constraint.
            migrationBuilder.Sql("CREATE EXTENSION IF NOT EXISTS btree_gist;");

            migrationBuilder.CreateTable(
                name: "chargers",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    location = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    power_kw = table.Column<decimal>(type: "numeric(5,1)", precision: 5, scale: 1, nullable: false),
                    connector_type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_chargers", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "reservations",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    charger_id = table.Column<int>(type: "integer", nullable: false),
                    client_id = table.Column<Guid>(type: "uuid", nullable: false),
                    start_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    end_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    cancelled_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_reservations", x => x.id);
                    table.ForeignKey(
                        name: "fk_reservations_chargers_charger_id",
                        column: x => x.charger_id,
                        principalTable: "chargers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                table: "chargers",
                columns: new[] { "id", "connector_type", "location", "name", "power_kw" },
                values: new object[,]
                {
                    { 1, "Type 2", "Level -1, bay 12", "Charger A1", 11m },
                    { 2, "Type 2", "Level -1, bay 14", "Charger A2", 11m },
                    { 3, "Type 2", "Level -2, bay 3", "Charger B1", 22m },
                    { 4, "CCS", "Ground floor, entrance", "Fast charger C1", 50m },
                    { 5, "CCS", "Ground floor, entrance", "Fast charger C2", 150m }
                });

            migrationBuilder.CreateIndex(
                name: "ix_reservations_charger_id",
                table: "reservations",
                column: "charger_id");

            migrationBuilder.CreateIndex(
                name: "ix_reservations_client_id_start_utc",
                table: "reservations",
                columns: new[] { "client_id", "start_utc" });

            // Same rules as ReservationRules, enforced again by the database: 1–6 whole hours, starting on :00 or :30.
            migrationBuilder.Sql("""
                ALTER TABLE reservations
                    ADD CONSTRAINT ck_reservations_end_after_start
                        CHECK (end_utc > start_utc),
                    ADD CONSTRAINT ck_reservations_duration
                        CHECK (end_utc - start_utc BETWEEN interval '1 hour' AND interval '6 hours'),
                    ADD CONSTRAINT ck_reservations_whole_hours
                        CHECK (mod(extract(epoch FROM end_utc - start_utc)::bigint, 3600) = 0),
                    ADD CONSTRAINT ck_reservations_start_aligned
                        CHECK (mod(extract(epoch FROM start_utc)::bigint, 1800) = 0),
                    ADD CONSTRAINT ck_reservations_status
                        CHECK (status IN ('Active', 'Cancelled'));
                """);

            // No two active reservations of one charger may overlap. '[)' = half-open, so 10:00–12:00 and 12:00–14:00 fit.
            // Violations raise SQLSTATE 23P01 (exclusion_violation), mapped to 409 by the API.
            migrationBuilder.Sql("""
                ALTER TABLE reservations
                    ADD CONSTRAINT ex_reservations_no_overlap
                        EXCLUDE USING gist (
                            charger_id WITH =,
                            tstzrange(start_utc, end_utc, '[)') WITH &&
                        ) WHERE (status = 'Active');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Dropping the table also drops its CHECK and EXCLUDE constraints.
            migrationBuilder.DropTable(
                name: "reservations");

            migrationBuilder.DropTable(
                name: "chargers");

            migrationBuilder.Sql("DROP EXTENSION IF EXISTS btree_gist;");
        }
    }
}
