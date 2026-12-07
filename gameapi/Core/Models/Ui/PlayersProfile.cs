namespace Core.Models.Ui;

public class PlayerProfile
{
    public string Name      { get; set; } = "";
    public string AvatarUrl { get; set; } = "";
    public string Level     { get; set; } = "—";
    public string XpText    { get; set; } = "";
    public List<string> Chips { get; set; } = [];
}