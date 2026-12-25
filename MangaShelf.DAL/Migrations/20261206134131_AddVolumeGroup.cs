using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MangaShelf.DAL.Migrations
{
    /// <inheritdoc />
    public partial class AddVolumeGroup : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Volumes_Series_SeriesId",
                table: "Volumes");

            migrationBuilder.DropIndex(
                name: "IX_Volumes_SeriesId_Number_Title",
                table: "Volumes");

            migrationBuilder.AlterColumn<string>(
                name: "Title",
                table: "Volumes",
                type: "longtext",
                nullable: true,
                collation: "utf8mb4_unicode_ci",
                oldClrType: typeof(string),
                oldType: "varchar(255)",
                oldNullable: true)
                .OldAnnotation("Relational:Collation", "utf8mb4_unicode_ci");

            migrationBuilder.CreateTable(
                name: "VolumeGroups",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    Number = table.Column<int>(type: "int", nullable: true),
                    SeriesId = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    IsDeleted = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    DeletedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    CreatedBy = table.Column<string>(type: "longtext", nullable: false, collation: "utf8mb4_unicode_ci"),
                    UpdatedBy = table.Column<string>(type: "longtext", nullable: true, collation: "utf8mb4_unicode_ci")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VolumeGroups", x => x.Id);
                    table.ForeignKey(
                        name: "FK_VolumeGroups_Series_SeriesId",
                        column: x => x.SeriesId,
                        principalTable: "Series",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("Relational:Collation", "utf8mb4_unicode_ci");

            migrationBuilder.AddColumn<Guid>(
                name: "VolumeGroupId",
                table: "Volumes",
                type: "char(36)",
                nullable: true,
                collation: "ascii_general_ci");

            migrationBuilder.Sql("""
                INSERT INTO `VolumeGroups`
                    (`Id`, `Number`, `SeriesId`, `CreatedAt`, `UpdatedAt`, `IsDeleted`, `DeletedAt`, `CreatedBy`, `UpdatedBy`)
                SELECT `Id`, `Number`, `SeriesId`, `CreatedAt`, `UpdatedAt`, `IsDeleted`, `DeletedAt`, `CreatedBy`, `UpdatedBy`
                FROM `Volumes`;
                """);

            migrationBuilder.Sql("""
                UPDATE `Volumes`
                SET `VolumeGroupId` = `Id`;
                """);

            migrationBuilder.AlterColumn<Guid>(
                name: "VolumeGroupId",
                table: "Volumes",
                type: "char(36)",
                nullable: false,
                collation: "ascii_general_ci",
                oldClrType: typeof(Guid),
                oldType: "char(36)",
                oldNullable: true,
                oldCollation: "ascii_general_ci");

            migrationBuilder.DropColumn(
                name: "Number",
                table: "Volumes");

            migrationBuilder.DropColumn(
                name: "SeriesId",
                table: "Volumes");

            migrationBuilder.CreateIndex(
                name: "IX_Volumes_VolumeGroupId",
                table: "Volumes",
                column: "VolumeGroupId");

            migrationBuilder.CreateIndex(
                name: "IX_VolumeGroups_SeriesId_Number",
                table: "VolumeGroups",
                columns: new[] { "SeriesId", "Number" });

            migrationBuilder.AddForeignKey(
                name: "FK_Volumes_VolumeGroups_VolumeGroupId",
                table: "Volumes",
                column: "VolumeGroupId",
                principalTable: "VolumeGroups",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Volumes_VolumeGroups_VolumeGroupId",
                table: "Volumes");

            migrationBuilder.DropIndex(
                name: "IX_Volumes_VolumeGroupId",
                table: "Volumes");

            migrationBuilder.AddColumn<Guid>(
                name: "SeriesId",
                table: "Volumes",
                type: "char(36)",
                nullable: true,
                collation: "ascii_general_ci");

            migrationBuilder.AddColumn<int>(
                name: "Number",
                table: "Volumes",
                type: "int",
                nullable: true);

            migrationBuilder.Sql("""
                UPDATE `Volumes` AS v
                INNER JOIN `VolumeGroups` AS vg ON vg.`Id` = v.`VolumeGroupId`
                SET v.`SeriesId` = vg.`SeriesId`,
                    v.`Number` = vg.`Number`;
                """);

            migrationBuilder.AlterColumn<Guid>(
                name: "SeriesId",
                table: "Volumes",
                type: "char(36)",
                nullable: false,
                collation: "ascii_general_ci",
                oldClrType: typeof(Guid),
                oldType: "char(36)",
                oldNullable: true,
                oldCollation: "ascii_general_ci");

            migrationBuilder.DropTable(
                name: "VolumeGroups");

            migrationBuilder.DropColumn(
                name: "VolumeGroupId",
                table: "Volumes");

            migrationBuilder.AlterColumn<string>(
                name: "Title",
                table: "Volumes",
                type: "varchar(255)",
                nullable: true,
                collation: "utf8mb4_unicode_ci",
                oldClrType: typeof(string),
                oldType: "longtext",
                oldNullable: true)
                .OldAnnotation("Relational:Collation", "utf8mb4_unicode_ci");

            migrationBuilder.CreateIndex(
                name: "IX_Volumes_SeriesId_Number_Title",
                table: "Volumes",
                columns: new[] { "SeriesId", "Number", "Title" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Volumes_Series_SeriesId",
                table: "Volumes",
                column: "SeriesId",
                principalTable: "Series",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
