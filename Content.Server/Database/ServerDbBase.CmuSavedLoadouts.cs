using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Content.Server.Database;

// CMU14: loadouts saved at the automated loadout vendor, one row of compressed JSON per player.
public abstract partial class ServerDbBase
{
    public async Task<byte[]?> GetCmuSavedLoadoutsAsync(Guid player)
    {
        await using var db = await GetDb();

        // CMU14: no aliases. SnakeCaseConvention expects snake_case result columns.
        var rows = await db.DbContext.Database
            .SqlQuery<CmuSavedLoadoutsRow>($"SELECT data FROM cmu_saved_loadouts WHERE player_user_id = {player}")
            .ToListAsync();

        return rows.FirstOrDefault()?.Data;
    }

    /// <summary>Keeps what is stored if it is newer: servers can share a database, and one may write late after failing to.</summary>
    public async Task SetCmuSavedLoadoutsAsync(Guid player, byte[] data, long modified)
    {
        await using var db = await GetDb();
        await db.DbContext.Database.ExecuteSqlAsync($"""
INSERT INTO cmu_saved_loadouts (player_user_id, data, modified)
VALUES ({player}, {data}, {modified})
ON CONFLICT (player_user_id) DO UPDATE
SET data = EXCLUDED.data, modified = EXCLUDED.modified
WHERE cmu_saved_loadouts.modified <= EXCLUDED.modified
""");
    }

    private sealed class CmuSavedLoadoutsRow
    {
        public byte[] Data { get; set; } = Array.Empty<byte>();
    }
}
