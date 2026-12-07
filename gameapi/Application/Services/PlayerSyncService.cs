using System.Net;
using Core.Db;
using Infrastructure.ApiClients.Steam;
using Infrastructure.Database.Steam;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace Application.Services;

public class PlayerSyncService
{
    private readonly SteamPlayerClient _profileApi;
    private readonly SteamLibraryClient _libraryApi;
    private readonly SteamDatabaseManager _db;

    public PlayerSyncService(
        SteamPlayerClient profileApi,
        SteamLibraryClient libraryApi,
        SteamDatabaseManager db)
    {
        _profileApi = profileApi;
        _libraryApi = libraryApi;
        _db = db;
    }

    /// <summary>Runs both steps in the right order: profiles first, then libraries.</summary>
    public async Task SyncAllAsync()
    {
        await EnrichProfilesAsync();
        await SyncPlayerLibrariesAsync();
    }

    // ------------------------------------------------------------------
    // Step 1: fill Personaname, avatar, country, visibility, etc.
    // ------------------------------------------------------------------
    public async Task EnrichProfilesAsync()
    {
        var temp = _db.GetUnsearchedPlayers();
        if (temp.Count == 0)
        {
            Console.WriteLine("No players missing a profile.");
            return;
        }
        int updated = 0;
        var ids = temp.Select(player => player.Id).ToList();
        foreach (var chunk in ids.Chunk(100))
        {
            try
            {
                var players = await WithRetryAsync(
                    () => _profileApi.GetPlayerBasicInfoAsync(string.Join(",", chunk)),
                    "profiles");

                foreach (var p in players)
                {
                    _db.UpdatePlayer(p);
                    updated++;
                }

                Console.WriteLine($"Profiles: {players.Count}/{chunk.Length} returned by Steam.");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Profiles: batch failed: {ex.Message}");
            }

            await Task.Delay(1_000);
        }

        Console.WriteLine($"Profiles updated: {updated}/{ids.Count}");
    }

    // ------------------------------------------------------------------
    // Step 2: fetch each player's owned games + playtime
    // ------------------------------------------------------------------
    public async Task SyncPlayerLibrariesAsync()
    {
        int skipped = _db.MarkPrivatePlayersLibSearched();
        Console.WriteLine($"Skipped {skipped} non-public profiles.");

        var temp = _db.GetUnsearchedPlayers();
        if (temp.Count == 0)
        {
            Console.WriteLine("No players waiting for a library sync.");
            return;
        }
        var ids= temp.Select(player => player.Id).ToList();
        foreach (var id in ids)
        {
            Console.WriteLine($"[{id}] Fetching library...");

            try
            {
                var library = await WithRetryAsync(() => _libraryApi.GetLibraryAsync(id), id);

                if (library == null || library.Games.Count == 0)
                {
                    Console.WriteLine($"[{id}] Empty/private, skipping.");
                    _db.MarkLibSearched(id);
                }
                else
                {
                    foreach (var game in library.Games)
                    {
                        _db.AddGame(Game.MapOwnedstat(game));
                        _db.LinkGame(id, game.Appid.ToString(), game.Playtime_forever.ToString());
                    }

                    _db.MarkLibSearched(id);
                    Console.WriteLine($"[{id}] Done. {library.Games.Count} games.");
                }
            }
            catch (TaskCanceledException)
            {
                // not marked, so it will be retried on the next run
                Console.WriteLine($"[{id}] Timed out, will retry next run.");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[{id}] Error: {ex.Message}");
            }

            await Task.Delay(1_500);
        }
    }

    // ------------------------------------------------------------------
    // Retries on HTTP 429 (waits 60s), gives up after maxRetries
    // ------------------------------------------------------------------
    private static async Task<T> WithRetryAsync<T>(Func<Task<T>> call, string label, int maxRetries = 3)
    {
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                return await call();
            }
            catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.TooManyRequests
                                                  && attempt < maxRetries)
            {
                Console.WriteLine($"[{label}] Rate limited! Waiting 60s... (retry {attempt + 1}/{maxRetries})");
                await Task.Delay(60_000);
            }
        }
    }
}