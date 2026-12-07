namespace Core.Models.Ui;

public class GameResult
{
    public string Id        { get; set; } = "";
    public string Name      { get; set; } = "";
    public string BannerUrl { get; set; } = "";

    // display strings
    public string HoursForever      { get; set; } = "0.0h";
    public string Hours2Weeks       { get; set; } = "—";
    public string LastPlayed        { get; set; } = "Never";
    public string LastPlayedRelative { get; set; } = "";

    // raw values for sorting / bars
    public long   MinutesForever { get; set; }
    public int    Minutes2Weeks  { get; set; }
    public long   LastPlayedUnix { get; set; }
    public double Share          { get; set; }   // 0..1, relative to the most played game

    public bool HasRecent => Minutes2Weeks > 0;
}