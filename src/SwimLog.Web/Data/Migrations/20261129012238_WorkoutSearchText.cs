using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SwimLog.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class WorkoutSearchText : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "SearchText",
                table: "Workouts",
                type: "nvarchar(max)",
                nullable: false,
                defaultValue: "");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "SearchText",
                table: "Workouts");
        }
    }
}
