using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ISKOTrack.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddStudentContactRecords : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "PupWebmail",
                table: "AspNetUsers",
                type: "nvarchar(256)",
                maxLength: 256,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RegisteredStudentNumber",
                table: "AspNetUsers",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.Sql("""
                UPDATE u SET RegisteredStudentNumber = UPPER(TRIM(p.StudentNumber))
                FROM AspNetUsers u INNER JOIN StudentProfiles p ON p.UserId = u.Id
                WHERE TRIM(p.StudentNumber) <> '';

                UPDATE u SET PupWebmail = LOWER(u.Email)
                FROM AspNetUsers u
                WHERE u.Email LIKE '%@iskolarngbayan.pup.edu.ph'
                  AND EXISTS (SELECT 1 FROM AspNetUserRoles ur
                      JOIN AspNetRoles r ON r.Id = ur.RoleId
                      WHERE ur.UserId = u.Id AND r.NormalizedName = 'STUDENT');
                """);

            migrationBuilder.CreateIndex(
                name: "IX_AspNetUsers_PupWebmail",
                table: "AspNetUsers",
                column: "PupWebmail",
                unique: true,
                filter: "[PupWebmail] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_AspNetUsers_RegisteredStudentNumber",
                table: "AspNetUsers",
                column: "RegisteredStudentNumber",
                unique: true,
                filter: "[RegisteredStudentNumber] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_AspNetUsers_PupWebmail",
                table: "AspNetUsers");

            migrationBuilder.DropIndex(
                name: "IX_AspNetUsers_RegisteredStudentNumber",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "PupWebmail",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "RegisteredStudentNumber",
                table: "AspNetUsers");
        }
    }
}
