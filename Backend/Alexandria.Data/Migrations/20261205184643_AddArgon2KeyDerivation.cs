using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Alexandria.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddArgon2KeyDerivation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "KdfMemoryKiB",
                table: "FileVersions",
                type: "integer",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_FileEntry_Argon2id_Parameters",
                table: "FileVersions",
                sql: "\"KdfVersion\" IS DISTINCT FROM 2 OR (\"IterationCount\" IS NOT NULL AND \"KdfMemoryKiB\" IS NOT NULL)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_FileEntry_Argon2id_Parameters",
                table: "FileVersions");

            migrationBuilder.DropColumn(
                name: "KdfMemoryKiB",
                table: "FileVersions");
        }
    }
}
