using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HealthTestRecommendation.Web.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddMlIntegrationFields : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_DoctorTestDecisions_RecommendedTests_RecommendedTestId",
                table: "DoctorTestDecisions");

            migrationBuilder.AddColumn<string>(
                name: "MlFeatureName",
                table: "Symptoms",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "AiResponseSnapshotJson",
                table: "SeverityResults",
                type: "nvarchar(max)",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(4000)",
                oldMaxLength: 4000,
                oldNullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ModelVersion",
                table: "SeverityResults",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<float>(
                name: "SeverityConfidence",
                table: "SeverityResults",
                type: "real",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SeverityExplanation",
                table: "SeverityResults",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Priority",
                table: "RecommendedTests",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<float>(
                name: "Probability",
                table: "RecommendedTests",
                type: "real",
                nullable: true);

            migrationBuilder.AddForeignKey(
                name: "FK_DoctorTestDecisions_RecommendedTests_RecommendedTestId",
                table: "DoctorTestDecisions",
                column: "RecommendedTestId",
                principalTable: "RecommendedTests",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_DoctorTestDecisions_RecommendedTests_RecommendedTestId",
                table: "DoctorTestDecisions");

            migrationBuilder.DropColumn(
                name: "MlFeatureName",
                table: "Symptoms");

            migrationBuilder.DropColumn(
                name: "ModelVersion",
                table: "SeverityResults");

            migrationBuilder.DropColumn(
                name: "SeverityConfidence",
                table: "SeverityResults");

            migrationBuilder.DropColumn(
                name: "SeverityExplanation",
                table: "SeverityResults");

            migrationBuilder.DropColumn(
                name: "Priority",
                table: "RecommendedTests");

            migrationBuilder.DropColumn(
                name: "Probability",
                table: "RecommendedTests");

            migrationBuilder.AlterColumn<string>(
                name: "AiResponseSnapshotJson",
                table: "SeverityResults",
                type: "nvarchar(4000)",
                maxLength: 4000,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(max)",
                oldNullable: true);

            migrationBuilder.AddForeignKey(
                name: "FK_DoctorTestDecisions_RecommendedTests_RecommendedTestId",
                table: "DoctorTestDecisions",
                column: "RecommendedTestId",
                principalTable: "RecommendedTests",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }
    }
}
