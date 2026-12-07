namespace Core.Db;

public class PlayerGameEntry
{
    public string GameId { get; set; } = "";
    public string? Name { get; set; }
    public long PlaytimeForever { get; set; }   // minutes
    public int Playtime2Weeks { get; set; }     // minutes
    public long LastPlayedAt { get; set; }      // unix seconds, 0 = never
}