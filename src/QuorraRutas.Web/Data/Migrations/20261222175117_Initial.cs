using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace QuorraRutas.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class Initial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Places",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Spot_Name = table.Column<string>(type: "TEXT", nullable: false),
                    Spot_Address = table.Column<string>(type: "TEXT", nullable: false),
                    Spot_PlaceId = table.Column<string>(type: "TEXT", nullable: true),
                    Spot_Lat = table.Column<double>(type: "REAL", nullable: true),
                    Spot_Lng = table.Column<double>(type: "REAL", nullable: true),
                    Spot_LocatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    Spot_Manual = table.Column<bool>(type: "INTEGER", nullable: false),
                    Spot_Precise = table.Column<bool>(type: "INTEGER", nullable: false),
                    IsHome = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Places", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Trips",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Name = table.Column<string>(type: "TEXT", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    Start_Name = table.Column<string>(type: "TEXT", nullable: true),
                    Start_Address = table.Column<string>(type: "TEXT", nullable: true),
                    Start_PlaceId = table.Column<string>(type: "TEXT", nullable: true),
                    Start_Lat = table.Column<double>(type: "REAL", nullable: true),
                    Start_Lng = table.Column<double>(type: "REAL", nullable: true),
                    Start_LocatedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    Start_Manual = table.Column<bool>(type: "INTEGER", nullable: true),
                    Start_Precise = table.Column<bool>(type: "INTEGER", nullable: true),
                    ReturnToStart = table.Column<bool>(type: "INTEGER", nullable: false),
                    OptimizeBy = table.Column<string>(type: "TEXT", nullable: false),
                    OptimizedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    Approximate = table.Column<bool>(type: "INTEGER", nullable: false),
                    ReturnMeters = table.Column<int>(type: "INTEGER", nullable: true),
                    ReturnSeconds = table.Column<int>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Trips", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Usage",
                columns: table => new
                {
                    Month = table.Column<string>(type: "TEXT", nullable: false),
                    Service = table.Column<string>(type: "TEXT", nullable: false),
                    Count = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Usage", x => new { x.Month, x.Service });
                });

            migrationBuilder.CreateTable(
                name: "Stops",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    TripId = table.Column<int>(type: "INTEGER", nullable: false),
                    Position = table.Column<int>(type: "INTEGER", nullable: false),
                    Spot_Name = table.Column<string>(type: "TEXT", nullable: false),
                    Spot_Address = table.Column<string>(type: "TEXT", nullable: false),
                    Spot_PlaceId = table.Column<string>(type: "TEXT", nullable: true),
                    Spot_Lat = table.Column<double>(type: "REAL", nullable: true),
                    Spot_Lng = table.Column<double>(type: "REAL", nullable: true),
                    Spot_LocatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    Spot_Manual = table.Column<bool>(type: "INTEGER", nullable: false),
                    Spot_Precise = table.Column<bool>(type: "INTEGER", nullable: false),
                    Status = table.Column<string>(type: "TEXT", nullable: false),
                    Pin = table.Column<string>(type: "TEXT", nullable: false),
                    LegMeters = table.Column<int>(type: "INTEGER", nullable: true),
                    LegSeconds = table.Column<int>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Stops", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Stops_Trips_TripId",
                        column: x => x.TripId,
                        principalTable: "Trips",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Stops_TripId",
                table: "Stops",
                column: "TripId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Places");

            migrationBuilder.DropTable(
                name: "Stops");

            migrationBuilder.DropTable(
                name: "Usage");

            migrationBuilder.DropTable(
                name: "Trips");
        }
    }
}
