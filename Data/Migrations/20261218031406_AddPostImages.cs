using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ISKOTrack.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddPostImages : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ImageId",
                table: "Scholarships",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ImageId",
                table: "Announcements",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "StoredImages",
                columns: table => new
                {
                    StoredImageId = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ContentType = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Data = table.Column<byte[]>(type: "varbinary(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StoredImages", x => x.StoredImageId);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Scholarships_ImageId",
                table: "Scholarships",
                column: "ImageId");

            migrationBuilder.CreateIndex(
                name: "IX_Announcements_ImageId",
                table: "Announcements",
                column: "ImageId");

            migrationBuilder.AddForeignKey(
                name: "FK_Announcements_StoredImages_ImageId",
                table: "Announcements",
                column: "ImageId",
                principalTable: "StoredImages",
                principalColumn: "StoredImageId");

            migrationBuilder.AddForeignKey(
                name: "FK_Scholarships_StoredImages_ImageId",
                table: "Scholarships",
                column: "ImageId",
                principalTable: "StoredImages",
                principalColumn: "StoredImageId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Announcements_StoredImages_ImageId",
                table: "Announcements");

            migrationBuilder.DropForeignKey(
                name: "FK_Scholarships_StoredImages_ImageId",
                table: "Scholarships");

            migrationBuilder.DropTable(
                name: "StoredImages");

            migrationBuilder.DropIndex(
                name: "IX_Scholarships_ImageId",
                table: "Scholarships");

            migrationBuilder.DropIndex(
                name: "IX_Announcements_ImageId",
                table: "Announcements");

            migrationBuilder.DropColumn(
                name: "ImageId",
                table: "Scholarships");

            migrationBuilder.DropColumn(
                name: "ImageId",
                table: "Announcements");
        }
    }
}
