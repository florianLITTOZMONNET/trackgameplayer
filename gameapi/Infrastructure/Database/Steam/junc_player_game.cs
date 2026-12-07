using Core.Db;
using Microsoft.Data.Sqlite;

namespace Infrastructure.Database.Steam;

public class junc_player_game : BaseDatabase
{
    
    public junc_player_game(string filename) : base(filename) { }
    protected override void Init()
    {
        Execute(@"
        CREATE TABLE IF NOT EXISTS juncPlayerGame (
            player_id TEXT,
            game_id TEXT,
            playtime_forever INTEGER NOT NULL DEFAULT 0,
            playtime_2weeks INTEGER NOT NULL DEFAULT 0,
            last_played_at INTEGER NOT NULL DEFAULT 0,
            PRIMARY KEY(player_id, game_id),
            FOREIGN KEY(game_id) REFERENCES Games(game_id),
            FOREIGN KEY(player_id) REFERENCES PlayersIds(player_id)
        )");
    }

    public bool link(string playerId, string gameId, long forever, int twoWeeks, long lastPlayed,
                     SqliteTransaction? tx = null)
    {
        try
        {
            using var cmd = _db.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = """
                INSERT INTO juncPlayerGame (player_id, game_id, playtime_forever, playtime_2weeks, last_played_at)
                VALUES (@p, @g, @f, @w, @l)
                ON CONFLICT(player_id, game_id) DO UPDATE SET
                    playtime_forever = excluded.playtime_forever,
                    playtime_2weeks  = excluded.playtime_2weeks,
                    last_played_at   = excluded.last_played_at;
                """;
            cmd.Parameters.AddWithValue("@p", playerId);
            cmd.Parameters.AddWithValue("@g", gameId);
            cmd.Parameters.AddWithValue("@f", forever);
            cmd.Parameters.AddWithValue("@w", twoWeeks);
            cmd.Parameters.AddWithValue("@l", lastPlayed);
            return cmd.ExecuteNonQuery() > 0;
        }
        catch { return false; }
    }

    public bool linkLibrary(string playerId, IEnumerable<Core.Models.steam.GameOwnedStats> games)
    {
        int count = 0, total = 0;
        using var tx = _db.BeginTransaction();
        foreach (var g in games)
        {
            total++;
            if (link(playerId, g.Appid.ToString(), g.Playtime_forever, g.Playtime_2weeks, g.Rtime_last_played, tx))
                count++;
        }
        tx.Commit();
        return count == total;
    }
    
    public List<PlayerGameEntry> GetLibraryDetailed(string playerId)
    {
        var result = new List<PlayerGameEntry>();
        using var cmd = _db.CreateCommand();
        cmd.CommandText = """
            SELECT j.game_id, g.name, j.playtime_forever, j.playtime_2weeks, j.last_played_at
            FROM juncPlayerGame j
            LEFT JOIN Games g ON g.game_id = j.game_id
            WHERE j.player_id = @p
            """;
        cmd.Parameters.AddWithValue("@p", playerId);
        using var r = cmd.ExecuteReader();
        while (r.Read())
            result.Add(new PlayerGameEntry
            {
                GameId          = r.GetString(0),
                Name            = r.IsDBNull(1) ? null : r.GetString(1),
                PlaytimeForever = r.GetInt64(2),
                Playtime2Weeks  = r.GetInt32(3),
                LastPlayedAt    = r.GetInt64(4)
            });
        return result;
    }


}