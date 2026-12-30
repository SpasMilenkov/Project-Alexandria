using Alexandria.Data.Sql;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Alexandria.Data.Migrations
{
    /// <inheritdoc />
    public partial class AllowReusingTrashedDirectoryNames : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Directories_ParentId_Name",
                table: "Directories");

            foreach (var script in EmbeddedSql.ReadFolder("DirectoryNames.AllowReusingTrashedDirectoryNames"))
                migrationBuilder.Sql(script);

            migrationBuilder.CreateIndex(
                name: "IX_Directories_LiveName",
                table: "Directories",
                columns: new[] { "OwnerId", "ParentId", "Name" },
                unique: true,
                filter: "\"DeletedAt\" IS NULL")
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.CreateIndex(
                name: "IX_Directories_ParentId",
                table: "Directories",
                column: "ParentId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Directories_LiveName",
                table: "Directories");

            migrationBuilder.DropIndex(
                name: "IX_Directories_ParentId",
                table: "Directories");

            migrationBuilder.CreateIndex(
                name: "IX_Directories_ParentId_Name",
                table: "Directories",
                columns: new[] { "ParentId", "Name" },
                unique: true);
        }
    }
}
