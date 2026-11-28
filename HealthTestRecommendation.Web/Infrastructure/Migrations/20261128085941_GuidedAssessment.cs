using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HealthTestRecommendation.Web.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class GuidedAssessment : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "AssessmentAge",
                table: "UserSessions",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AssessmentGender",
                table: "UserSessions",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Conditions",
                table: "UserSessions",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "DurationDays",
                table: "UserSessions",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "FollowUpIndex",
                table: "UserSessions",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "FollowUpQueueJson",
                table: "UserSessions",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Frequency",
                table: "UserSessions",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Intensity",
                table: "UserSessions",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "RedFlagAcknowledged",
                table: "UserSessions",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "WizardStep",
                table: "UserSessions",
                type: "nvarchar(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "SessionSymptoms",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    SessionId = table.Column<int>(type: "int", nullable: false),
                    SymptomId = table.Column<int>(type: "int", nullable: false),
                    Source = table.Column<int>(type: "int", nullable: false),
                    Prompt = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SessionSymptoms", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SessionSymptoms_Symptoms_SymptomId",
                        column: x => x.SymptomId,
                        principalTable: "Symptoms",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SessionSymptoms_UserSessions_SessionId",
                        column: x => x.SessionId,
                        principalTable: "UserSessions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SessionSymptoms_SessionId",
                table: "SessionSymptoms",
                column: "SessionId");

            migrationBuilder.CreateIndex(
                name: "IX_SessionSymptoms_SymptomId",
                table: "SessionSymptoms",
                column: "SymptomId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SessionSymptoms");

            migrationBuilder.DropColumn(
                name: "AssessmentAge",
                table: "UserSessions");

            migrationBuilder.DropColumn(
                name: "AssessmentGender",
                table: "UserSessions");

            migrationBuilder.DropColumn(
                name: "Conditions",
                table: "UserSessions");

            migrationBuilder.DropColumn(
                name: "DurationDays",
                table: "UserSessions");

            migrationBuilder.DropColumn(
                name: "FollowUpIndex",
                table: "UserSessions");

            migrationBuilder.DropColumn(
                name: "FollowUpQueueJson",
                table: "UserSessions");

            migrationBuilder.DropColumn(
                name: "Frequency",
                table: "UserSessions");

            migrationBuilder.DropColumn(
                name: "Intensity",
                table: "UserSessions");

            migrationBuilder.DropColumn(
                name: "RedFlagAcknowledged",
                table: "UserSessions");

            migrationBuilder.DropColumn(
                name: "WizardStep",
                table: "UserSessions");
        }
    }
}
