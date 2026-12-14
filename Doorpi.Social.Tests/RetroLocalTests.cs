using System.Net;
using System.Text.Json;
using Doorpi;

internal static class RetroLocalTests
{
    private const string Ulid = "00003EMFWR7XB8SDPEHB3K56ZQ";
    private const string TestKey = "dummy/key&plus+";
    private static readonly RetroCollection Empty = new(new RetroAccount(Ulid, "Player", null, null), false, []);

    private static void Check(bool value, string detail)
    {
        if (!value) throw new Exception("RetroAchievements local — " + detail);
    }

    private sealed class Transport(Func<Uri, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage message, CancellationToken cancellationToken)
        {
            var uri = message.RequestUri!;
            Check(uri.GetLeftPart(UriPartial.Authority) == "https://retroachievements.org" &&
                message.Method == HttpMethod.Get && uri.Query.EndsWith("&y=" + Uri.EscapeDataString(TestKey)), "requisição indevida");
            return Task.FromResult(respond(uri));
        }
    }

    private static HttpResponseMessage Json(object body) =>
        new(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(body)) };

    private static async Task Expect(string code, Func<Task> action)
    {
        try { await action(); }
        catch (RetroException error) when (error.Code == code)
        {
            Check(!error.ToString().Contains("dummy") && !error.ToString().Contains("Player"), "dados expostos no erro");
            return;
        }
        throw new Exception("Erro esperado — " + code);
    }

    internal static async Task Run()
    {
        using var profileTransport = new HttpClient(new Transport(uri =>
        {
            Check(uri.AbsolutePath == "/API/API_GetUserProfile.php", "rota de perfil");
            return Json(new { User = "Player", ULID = Ulid, Motto = "TEST" });
        }));
        var profile = new RetroLocalClient(profileTransport, TestKey, TimeSpan.Zero);
        Check((await profile.Profile("player", default)).ULID == Ulid &&
            (await profile.Profile(Ulid, default)).Motto == "TEST", "vínculo pelo identificador estável");
        await Expect("retro_invalid_username", () => profile.Profile("Player&u=x", default));
        await Expect("retro_unavailable", () => profile.Profile("Player2", default));
        await Expect("retro_unavailable", () => profile.Profile(Ulid[..25] + "X", default));
        foreach (var (status, code) in new[] { (401, "retro_invalid_key"), (403, "retro_invalid_key"),
            (404, "retro_user_not_found"), (429, "retro_rate_limited"), (503, "retro_unavailable") })
        {
            using var bad = new HttpClient(new Transport(_ => new HttpResponseMessage((HttpStatusCode)status)));
            await Expect(code, () => new RetroLocalClient(bad, TestKey).Profile("Player", default));
        }
        using var failing = new HttpClient(new Transport(uri => throw new HttpRequestException(uri.ToString())));
        await Expect("retro_unavailable", () => new RetroLocalClient(failing, TestKey).Profile("Player", default));

        var queried = new List<int>();
        string fault = "";
        int total = 14;
        HttpResponseMessage Reply(Uri uri)
        {
            var query = System.Web.HttpUtility.ParseQueryString(uri.Query);
            if (uri.AbsolutePath == "/API/API_GetUserCompletionProgress.php")
            {
                Check(query["u"] == Ulid && query["c"] == "500", "paginação por ULID");
                var offset = int.Parse(query["o"]!);
                var results = Enumerable.Range(offset + 1, Math.Min(8, total - offset))
                    .Select(id => new { GameID = fault == "duplicate" ? 1 : id, ConsoleID = 4,
                        Title = id == 14 ? "Title [Subset - Bonus]" : "Title " + id, MaxPossible = 2,
                        NumAwarded = fault == "refresh" && id == 12 ? 1 : 2, NumAwardedHardcore = 2 }).ToArray();
                return Json(new { Total = total, Count = results.Length, Results = results });
            }
            if (uri.AbsolutePath == "/API/API_GetGameExtended.php")
            {
                Check(query["f"] == "3", "catálogo oficial");
                int id = int.Parse(query["i"]!);
                queried.Add(id);
                if (id == 1 && fault == "") return new HttpResponseMessage(HttpStatusCode.BadGateway);
                var result = new Dictionary<string, object?> {
                    ["ID"] = id, ["ConsoleID"] = 4, ["Title"] = "Title " + id, ["ConsoleName"] = "Console",
                    ["ParentGameID"] = id == 2 ? 99 : null, ["NumAchievements"] = 2, ["NumDistinctPlayers"] = 3,
                    ["Achievements"] = new Dictionary<int, object> {
                        [11] = new { ID = 11, Title = "First", Description = "Description", Points = 5, TrueRatio = 17, NumAwarded = 1 },
                        [22] = new { ID = 22, Title = "Second", NumAwarded = 4 }
                    }
                };
                if (fault == "missing") result.Remove("ParentGameID");
                return Json(result);
            }
            Check(uri.AbsolutePath == "/API/API_GetGameInfoAndUserProgress.php" && query["u"] == Ulid, "rota de progresso");
            int game = int.Parse(query["g"]!);
            Check(game != 2 && game != 14, "subconjunto indevido");
            return Json(new { ID = game, ConsoleID = 4, ParentGameID = (int?)null, NumAchievements = 2,
                Achievements = new Dictionary<int, object> {
                    [11] = new { ID = 11, DateEarned = "2024-01-02 00:00:00", DateEarnedHardcore = "2024-01-03T04:00:00Z" },
                    [fault == "different" ? 23 : 22] = new { ID = fault == "different" ? 23 : 22,
                        DateEarnedHardcore = fault == "date" ? "invalid" : "2024-01-03T04:00:00+01:00" },
                    [33] = new { ID = 33, DateEarned = "2024-03-01 00:00:00" }
                } });
        }

        using var http = new HttpClient(new Transport(Reply));
        var client = new RetroLocalClient(http, TestKey, TimeSpan.Zero);
        var first = await client.Sync(Empty, default);
        Check(queried.Count == 12 && first.Games.Length == 10 && first.Syncing &&
            first.PendingGameIds is [13] && first.Connection.LastSyncError == "retro_partial", "limite do primeiro lote");
        queried.Clear();
        var restored = JsonSerializer.Deserialize<RetroCollection>(JsonSerializer.Serialize(first))!;
        var second = await new RetroLocalClient(http, TestKey, TimeSpan.Zero).Sync(restored, default);
        Check(queried is [13] && !second.Syncing && second.Games.Length == 11 &&
            second.Connection.LastSyncError == "retro_partial", "retomada após falha parcial");
        var set = second.Games.First();
        var item = set.Achievements[0];
        Check(set.Total == 2 && set.Unlocked == 2 && set.Hardcore == 2 &&
            item.UnlockedAt == new DateTimeOffset(2024,1,2,0,0,0,TimeSpan.Zero).ToUnixTimeSeconds() &&
            set.Achievements[1].UnlockedAt == new DateTimeOffset(2024,1,3,3,0,0,TimeSpan.Zero).ToUnixTimeSeconds(),
            "IDs oficiais, UTC e desbloqueio hardcore sem duplicação");
        Check(item.Points == 5 && item.RetroPoints == 17 && item.NumAwarded == 1 && item.NumDistinctPlayers == 3 &&
            item.GlobalUnlockPercent == 100d / 3 && set.Achievements[1].GlobalUnlockPercent == null, "raridade sem arredondamento");

        queried.Clear();
        fault = "refresh";
        second.Games[0] = set with { UpdatedAt = DateTimeOffset.UtcNow.AddDays(-2) };
        var refreshed = await client.Sync(second, default);
        Check(queried is [1, 2, 12, 3] && refreshed.Connection.LastSyncError == null, "prioridade e expiração do cache");
        fault = "duplicate";
        await Expect("retro_unavailable", () => client.Sync(refreshed, default));
        total = 1;
        var prior = refreshed.Games.Single(row => row.Id == 1) with { UpdatedAt = DateTimeOffset.UtcNow.AddDays(-2) };
        foreach (var error in new[] { "missing", "different", "date" })
        {
            fault = error;
            var partial = await client.Sync(Empty with { Games = [prior] }, default);
            Check(partial.Games.Single() == prior && partial.Connection.LastSyncError == "retro_partial",
                "preservação do último conjunto íntegro após " + error);
        }
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        try { await client.Sync(Empty, cancelled.Token); throw new Exception("Cancelamento ignorado"); }
        catch (OperationCanceledException) when (cancelled.IsCancellationRequested) { }
        Console.WriteLine("PASS RetroAchievements local — perfil, catálogo, lotes, preservação e raridade.");
    }
}
