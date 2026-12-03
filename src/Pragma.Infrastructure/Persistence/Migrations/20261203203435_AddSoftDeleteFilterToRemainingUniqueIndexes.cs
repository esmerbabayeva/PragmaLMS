using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Pragma.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSoftDeleteFilterToRemainingUniqueIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_LessonProgresses_StudentId_LessonId",
                table: "LessonProgresses");

            migrationBuilder.DropIndex(
                name: "IX_Enrollments_StudentId_CourseId",
                table: "Enrollments");

            migrationBuilder.DropIndex(
                name: "IX_CohortEnrollments_CohortId_StudentId",
                table: "CohortEnrollments");

            migrationBuilder.DropIndex(
                name: "IX_AttendanceRecords_CohortId_StudentId_Date",
                table: "AttendanceRecords");

            migrationBuilder.CreateIndex(
                name: "IX_LessonProgresses_StudentId_LessonId",
                table: "LessonProgresses",
                columns: new[] { "StudentId", "LessonId" },
                unique: true,
                filter: "[IsDeleted] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_Enrollments_StudentId_CourseId",
                table: "Enrollments",
                columns: new[] { "StudentId", "CourseId" },
                unique: true,
                filter: "[IsDeleted] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_CohortEnrollments_CohortId_StudentId",
                table: "CohortEnrollments",
                columns: new[] { "CohortId", "StudentId" },
                unique: true,
                filter: "[IsDeleted] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_AttendanceRecords_CohortId_StudentId_Date",
                table: "AttendanceRecords",
                columns: new[] { "CohortId", "StudentId", "Date" },
                unique: true,
                filter: "[IsDeleted] = 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_LessonProgresses_StudentId_LessonId",
                table: "LessonProgresses");

            migrationBuilder.DropIndex(
                name: "IX_Enrollments_StudentId_CourseId",
                table: "Enrollments");

            migrationBuilder.DropIndex(
                name: "IX_CohortEnrollments_CohortId_StudentId",
                table: "CohortEnrollments");

            migrationBuilder.DropIndex(
                name: "IX_AttendanceRecords_CohortId_StudentId_Date",
                table: "AttendanceRecords");

            migrationBuilder.CreateIndex(
                name: "IX_LessonProgresses_StudentId_LessonId",
                table: "LessonProgresses",
                columns: new[] { "StudentId", "LessonId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Enrollments_StudentId_CourseId",
                table: "Enrollments",
                columns: new[] { "StudentId", "CourseId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CohortEnrollments_CohortId_StudentId",
                table: "CohortEnrollments",
                columns: new[] { "CohortId", "StudentId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AttendanceRecords_CohortId_StudentId_Date",
                table: "AttendanceRecords",
                columns: new[] { "CohortId", "StudentId", "Date" },
                unique: true);
        }
    }
}
