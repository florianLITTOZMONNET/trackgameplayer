using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Input;
using Core.Models.Ui;
using Infrastructure.Database.Steam;
using Microsoft.Extensions.DependencyInjection;
using ReactiveUI;

namespace UI.ViewModels;

public class SteamViewModel : ViewModelBase
{
    private const string Hint = "Enter a 64-bit Steam ID above and press Search.";

    private readonly SteamDatabaseManager _db;
    private List<GameResult> _allGames = [];

    private string _inputText = "";
    private string _resultText = Hint;
    private string _filterText = "";
    private string _selectedSort = "Most played";
    private string _shownText = "";
    private bool _recentOnly;
    private bool _hideUnplayed;
    private PlayerProfile? _profile;
    private List<StatTile> _stats = [];
    private List<GameResult> _games = [];

    public string[] SortOptions { get; } = ["Most played", "Recent (2 weeks)", "Last played", "Name"];

    public string InputText    { get => _inputText;    set => this.RaiseAndSetIfChanged(ref _inputText, value); }
    public string ResultText   { get => _resultText;   set => this.RaiseAndSetIfChanged(ref _resultText, value); }
    public string FilterText   { get => _filterText;   set => this.RaiseAndSetIfChanged(ref _filterText, value); }
    public string SelectedSort { get => _selectedSort; set => this.RaiseAndSetIfChanged(ref _selectedSort, value); }
    public string ShownText    { get => _shownText;    set => this.RaiseAndSetIfChanged(ref _shownText, value); }
    public bool RecentOnly     { get => _recentOnly;   set => this.RaiseAndSetIfChanged(ref _recentOnly, value); }
    public bool HideUnplayed   { get => _hideUnplayed; set => this.RaiseAndSetIfChanged(ref _hideUnplayed, value); }

    public PlayerProfile? Profile
    {
        get => _profile;
        set
        {
            this.RaiseAndSetIfChanged(ref _profile, value);
            this.RaisePropertyChanged(nameof(HasProfile));
        }
    }
    public bool HasProfile => _profile != null;

    public List<StatTile> Stats
    {
        get => _stats;
        set
        {
            this.RaiseAndSetIfChanged(ref _stats, value);
            this.RaisePropertyChanged(nameof(HasStats));
        }
    }
    public bool HasStats => _stats.Count > 0;

    public List<GameResult> Games
    {
        get => _games;
        set
        {
            this.RaiseAndSetIfChanged(ref _games, value);
            this.RaisePropertyChanged(nameof(HasGames));
        }
    }
    public bool HasGames => _games.Count > 0;

    public ICommand SearchCommand { get; }
    public ICommand BackCommand   { get; }

    public SteamViewModel(Action<ViewModelBase> navigate)
    {
        _db = App.Services.GetRequiredService<SteamDatabaseManager>();

        SearchCommand = ReactiveCommand.Create(Search);
        BackCommand   = ReactiveCommand.Create(() => navigate(new SelectorViewModel(navigate)));

        this.WhenAnyValue(x => x.FilterText, x => x.SelectedSort, x => x.RecentOnly, x => x.HideUnplayed)
            .Subscribe(_ => ApplyFilter());
    }

    private void Search()
    {
        var id = InputText.Trim();
        if (id.Length == 0)
        {
            ResultText = Hint;
            return;
        }

        Profile = BuildProfile(id);

        var entries = _db.GetLibraryDetailed(id);
        long maxMin = entries.Count > 0 ? entries.Max(e => e.PlaytimeForever) : 0;

        _allGames = entries
            .Select(e => new GameResult
            {
                Id                 = e.GameId,
                Name               = e.Name ?? e.GameId,
                BannerUrl          = $"https://cdn.akamai.steamstatic.com/steam/apps/{e.GameId}/header.jpg",
                MinutesForever     = e.PlaytimeForever,
                Minutes2Weeks      = e.Playtime2Weeks,
                LastPlayedUnix     = e.LastPlayedAt,
                Share              = maxMin > 0 ? (double)e.PlaytimeForever / maxMin : 0,
                HoursForever       = FormatHours(e.PlaytimeForever),
                Hours2Weeks        = e.Playtime2Weeks > 0 ? FormatHours(e.Playtime2Weeks) : "—",
                LastPlayed         = FormatDate(e.LastPlayedAt, "Never"),
                LastPlayedRelative = FormatRelative(e.LastPlayedAt)
            })
            .ToList();

        if (_allGames.Count == 0)
        {
            Stats = [];
            ResultText = "No games found for that Steam ID.";
        }
        else
        {
            ResultText = "";
            Stats =
            [
                new StatTile { Label = "Games",         Value = _allGames.Count.ToString("N0", CultureInfo.InvariantCulture) },
                new StatTile { Label = "Total playtime", Value = FormatHours(_allGames.Sum(g => g.MinutesForever)) },
                new StatTile { Label = "Last 2 weeks",  Value = FormatHours(_allGames.Sum(g => (long)g.Minutes2Weeks)) },
                new StatTile { Label = "Never played",  Value = _allGames.Count(g => g.MinutesForever == 0).ToString("N0", CultureInfo.InvariantCulture) }
            ];
        }

        ApplyFilter();
    }

    private void ApplyFilter()
    {
        IEnumerable<GameResult> q = _allGames;

        var f = FilterText.Trim();
        if (f.Length > 0)
            q = q.Where(g => g.Name.Contains(f, StringComparison.OrdinalIgnoreCase));
        if (RecentOnly)
            q = q.Where(g => g.Minutes2Weeks > 0);
        if (HideUnplayed)
            q = q.Where(g => g.MinutesForever > 0);

        q = SelectedSort switch
        {
            "Recent (2 weeks)" => q.OrderByDescending(g => g.Minutes2Weeks).ThenByDescending(g => g.MinutesForever),
            "Last played"      => q.OrderByDescending(g => g.LastPlayedUnix),
            "Name"             => q.OrderBy(g => g.Name, StringComparer.OrdinalIgnoreCase),
            _                  => q.OrderByDescending(g => g.MinutesForever)
        };

        Games = q.ToList();

        if (_allGames.Count > 0)
        {
            ShownText  = $"Showing {Games.Count:N0} of {_allGames.Count:N0}";
            ResultText = Games.Count == 0 ? "No games match your filters." : "";
        }
        else
        {
            ShownText = "";
        }
    }

    private PlayerProfile? BuildProfile(string id)
    {
        var p = _db.GetPlayer(id);
        if (p is null || p.Personaname is null) return null;   // known ID, profile not enriched yet

        var chips = new List<string>();
        if (!string.IsNullOrWhiteSpace(p.CountryCode)) chips.Add(p.CountryCode!);
        if ((p.TimeCreated ?? 0) > 0) chips.Add($"Member since {FormatDate(p.TimeCreated ?? 0, "—")}");
        if ((p.LastLogoff ?? 0) > 0)  chips.Add($"Last seen {FormatDate(p.LastLogoff ?? 0, "—")}");
        chips.Add(p.Visibility == 3 ? "Public" : "Private / limited");

        return new PlayerProfile
        {
            Name      = p.Personaname,
            AvatarUrl = p.AvatarFull ?? "",
            Level     = p.SteamLevel > 0 ? p.SteamLevel.ToString(CultureInfo.InvariantCulture) : "—",
            XpText    = p.SteamLevel > 0
                ? $"{p.Xp.ToString("N0", CultureInfo.InvariantCulture)} XP"
                : "no badge sync yet",
            Chips     = chips
        };
    }

    private static string FormatHours(long minutes)
        => $"{(minutes / 60).ToString("N0", CultureInfo.InvariantCulture)}.{(minutes % 60) / 6}h";

    private static string FormatDate(long unix, string whenEmpty)
        => unix <= 0
            ? whenEmpty
            : DateTimeOffset.FromUnixTimeSeconds(unix).ToLocalTime().ToString("yyyy-MM-dd");

    private static string FormatRelative(long unix)
    {
        if (unix <= 0) return "";
        var days = (DateTimeOffset.UtcNow - DateTimeOffset.FromUnixTimeSeconds(unix)).TotalDays;
        if (days < 1)   return "today";
        if (days < 2)   return "yesterday";
        if (days < 30)  return $"{(int)days} days ago";
        if (days < 365) return $"{(int)(days / 30)} mo ago";
        return $"{(int)(days / 365)} y ago";
    }
}