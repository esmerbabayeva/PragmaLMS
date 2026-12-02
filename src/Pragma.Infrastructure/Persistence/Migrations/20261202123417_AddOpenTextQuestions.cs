using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Pragma.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddOpenTextQuestions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "ReviewedAtUtc",
                table: "QuizAttempts",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ReviewedByUserId",
                table: "QuizAttempts",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AiFeedback",
                table: "QuizAttemptAnswers",
                type: "nvarchar(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "AiSuggestedPoints",
                table: "QuizAttemptAnswers",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "AwardedPoints",
                table: "QuizAttemptAnswers",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReviewerComment",
                table: "QuizAttemptAnswers",
                type: "nvarchar(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TextAnswer",
                table: "QuizAttemptAnswers",
                type: "nvarchar(4000)",
                maxLength: 4000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Rubric",
                table: "Questions",
                type: "nvarchar(4000)",
                maxLength: 4000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SampleAnswer",
                table: "Questions",
                type: "nvarchar(4000)",
                maxLength: 4000,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Type",
                table: "Questions",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.CreateIndex(
                name: "IX_QuizAttempts_Status",
                table: "QuizAttempts",
                column: "Status");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_QuizAttempts_Status",
                table: "QuizAttempts");

            migrationBuilder.DropColumn(
                name: "ReviewedAtUtc",
                table: "QuizAttempts");

            migrationBuilder.DropColumn(
                name: "ReviewedByUserId",
                table: "QuizAttempts");

            migrationBuilder.DropColumn(
                name: "AiFeedback",
                table: "QuizAttemptAnswers");

            migrationBuilder.DropColumn(
                name: "AiSuggestedPoints",
                table: "QuizAttemptAnswers");

            migrationBuilder.DropColumn(
                name: "AwardedPoints",
                table: "QuizAttemptAnswers");

            migrationBuilder.DropColumn(
                name: "ReviewerComment",
                table: "QuizAttemptAnswers");

            migrationBuilder.DropColumn(
                name: "TextAnswer",
                table: "QuizAttemptAnswers");

            migrationBuilder.DropColumn(
                name: "Rubric",
                table: "Questions");

            migrationBuilder.DropColumn(
                name: "SampleAnswer",
                table: "Questions");

            migrationBuilder.DropColumn(
                name: "Type",
                table: "Questions");
        }
    }
}
