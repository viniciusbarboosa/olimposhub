using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OlimposHub.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class UserProfilesCreatedAtIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "ix_user_profiles_created_at_id",
                table: "user_profiles",
                columns: new[] { "created_at", "id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_user_profiles_created_at_id",
                table: "user_profiles");
        }
    }
}
