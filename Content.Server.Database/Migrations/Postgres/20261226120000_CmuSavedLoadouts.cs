using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Content.Server.Database.Migrations.Postgres;

// CMU14: loadouts saved at the automated loadout vendor, one row of compressed JSON per player.
[DbContext(typeof(PostgresServerDbContext))]
[Migration("20261226120000_CmuSavedLoadouts")]
public partial class CmuSavedLoadouts : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE TABLE IF NOT EXISTS cmu_saved_loadouts (
                player_user_id uuid NOT NULL,
                data bytea NOT NULL,
                modified bigint NOT NULL DEFAULT 0,
                CONSTRAINT "PK_cmu_saved_loadouts" PRIMARY KEY (player_user_id)
            );
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DROP TABLE IF EXISTS cmu_saved_loadouts;
            """);
    }
}
