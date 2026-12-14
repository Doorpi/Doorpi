using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Doorpi;
using Doorpi.Steam;
using Doorpi.Storage;

internal static class SteamLinkTests
{
    private const string Account = "76561198000000000";
    private static readonly string Session = new('s', 43);
    private static readonly string Id = new('i', 43);

    private static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
    }

    private static async Task Expect<T>(Func<Task> run) where T : Exception
    {
        try { await run(); }
        catch (T) { return; }
        throw new Exception("Resposta indevida aceita pela Steam: " + typeof(T).Name);
    }

    private sealed class Worker : HttpMessageHandler
    {
        internal string? Challenge;
        internal bool Attack, Ready, Revoked, Expired;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri!;
            Check(url.GetLeftPart(UriPartial.Authority) == SteamLinkClient.Origin && url.Query.Length == 0 &&
                request.Method == HttpMethod.Post, "Origem ou verbo do Worker incorreto.");
            if (url.AbsolutePath == "/v1/disconnect")
            {
                Check(request.Headers.Authorization?.ToString() == "Bearer " + Session, "Sessão de desconexão incorreta.");
                Revoked = true;
                return new(HttpStatusCode.NoContent);
            }
            Check(request.Headers.Authorization == null && request.Content?.Headers.ContentType?.MediaType == "application/json",
                "O vínculo da Steam requer JSON sem credenciais.");
            using var doc = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken));
            if (url.AbsolutePath == "/v1/link/start")
            {
                Check(doc.RootElement.EnumerateObject().Count() == 1, "A criação de vínculo vazou o verificador.");
                Challenge = doc.RootElement.GetProperty("challenge").GetString();
                return new(HttpStatusCode.OK) { Content = JsonContent.Create(new {
                    id = Id, url = SteamLinkClient.Origin + (Attack ? ".example.org" : "") + "/v1/link/open?id=" + Id
                }) };
            }
            Check(url.AbsolutePath == "/v1/link/poll" && doc.RootElement.GetProperty("id").GetString() == Id, "Vínculo incorreto.");
            var verifier = doc.RootElement.GetProperty("verifier").GetString()!;
            string derived = Convert.ToBase64String(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)))
                .TrimEnd('=').Replace('+','-').Replace('/','_');
            Check(Challenge == derived && verifier.Length == 43, "Verificador incorreto.");
            if (Expired) return new(HttpStatusCode.Gone);
            if (!Ready) return new(HttpStatusCode.Accepted);
            return new(HttpStatusCode.OK) { Content = JsonContent.Create(new { steamId = Account, token = Session }) };
        }
    }

    private sealed class Library : HttpMessageHandler
    {
        internal int PlayerQueries;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var uri = request.RequestUri!;
            Check(uri.GetLeftPart(UriPartial.Authority) == SteamLinkClient.Origin &&
                request.Headers.Authorization?.ToString() == "Bearer " + Session, "Sessão não enviada somente ao Worker.");
            object body;
            if (uri.AbsolutePath.Contains("GetPlayerSummaries"))
                body = new { response = new { players = new[] { new { steamid = Account, personaname = "Teste", avatarfull = "" } } } };
            else if (uri.AbsolutePath.Contains("GetOwnedGames"))
                body = new { response = new { game_count = 21, games = Enumerable.Range(1, 21)
                    .Select(i => new { appid = i, name = "Jogo " + i, playtime_forever = 492 }) } };
            else if (uri.AbsolutePath.Contains("GetRecentlyPlayedGames"))
                body = new { response = new { total_count = 1, games = new[] { new { appid = 555, name = "Compartilhado", playtime_forever = 120 } } } };
            else if (uri.AbsolutePath.Contains("GetPlayerAchievements"))
            {
                PlayerQueries++;
                body = new { playerstats = new { steamID = Account, success = true, achievements = Array.Empty<object>() } };
            }
            else throw new InvalidOperationException("Método inesperado.");
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(body) });
        }
    }

    internal static async Task Run()
    {
        var worker = new Worker();
        using var http = new HttpClient(worker);
        var link = new SteamLinkClient(http);
        var attempt = await link.StartAsync(default);
        Check(await link.PollAsync(attempt, default) == null, "Vínculo pendente ativou uma sessão.");
        worker.Ready = true;
        var session = await link.PollAsync(attempt, default);
        Check(session?.SteamId == Account && session.Token == Session, "Sessão não recebida.");
        await link.DisconnectAsync(session!, default);
        Check(worker.Revoked, "Sessão não revogada.");
        worker.Expired = true;
        await Expect<SteamLinkException>(() => link.PollAsync(attempt, default));
        worker.Attack = true;
        await Expect<InvalidDataException>(() => link.StartAsync(default));

        var fixture = new Library();
        using var steamHttp = new HttpClient(fixture);
        using var cancel = new CancellationTokenSource();
        string root = Path.Combine(AppContext.BaseDirectory, "test-data", Guid.NewGuid().ToString("N"), "Doorpi");
        StateStorage.Initialize(root);
        var external = Directory.CreateDirectory(Path.Combine(root, "library", "steamapps"));
        File.WriteAllText(Path.Combine(external.FullName, "appmanifest_432.acf"), """{"appid" "432" "name" "Instalado"}""");
        File.WriteAllText(Path.Combine(external.FullName, "appmanifest_433.acf"), """{"appid" "999" "name" "Conflito"}""");
        var stats = Directory.CreateDirectory(Path.Combine(root, "appcache", "stats"));
        uint user = (uint)ulong.Parse(Account);
        File.WriteAllBytes(Path.Combine(stats.FullName, $"UserGameStats_{user}_434.bin"), []);
        File.WriteAllBytes(Path.Combine(stats.FullName, $"UserGameStats_{user + 1}_435.bin"), []);
        foreach (int app in new[] { 434, 435 })
            File.WriteAllBytes(Path.Combine(stats.FullName, $"UserGameStatsSchema_{app}.bin"), []);
        var found = SteamLibraryDiscovery.Discover(root, [external.Parent!.FullName], Account, [], []);
        Check(found.Candidates.Keys.Order().SequenceEqual(new[] { 432, 434 }),
            "A descoberta local incluiu um jogo de outra conta ou um manifesto inconsistente.");
        await Expect<InvalidDataException>(() => Task.Run(() => found.ReadCachedUnlocks(new SteamProfileData { SteamId = "76561198000000001" })));
        var directory = Path.Combine(root, "Data", "users", "stage-fixture");
        var sessionPath = SteamProfileStore.SessionPath(directory);
        var oldProfile = new SteamProfileData { SteamId = Account, DisplayName = "Anterior",
            Games = [new() { AppId = 1, Id = "1", Name = "Jogo 1", PlaytimeMinutes = 200 }] };
        StateStorage.WriteBatch(SteamProfileStore.BuildWrites(directory, oldProfile));
        SteamProfileStore.SaveSession(directory, session!, StateStorage.GetRevision(sessionPath),
            StateStorage.GetRevision(Path.Combine(directory, SteamProfileStore.DataNames[0])));
        var sessionRevision = StateStorage.GetRevision(sessionPath);
        Check(!SteamProfileStore.HasSession(Path.Combine(root, "Data", "users", "outro")), "Uma sessão atravessou perfis.");
        bool active = true;
        SteamImportWriter OpenWriter() => new(directory, Account, sessionRevision, () => active);
        var writer = OpenWriter();
        var importer = new SteamWebApiClient(steamHttp)
        {
            CheckpointAsync = (data, token) =>
            {
                writer.Stage(data, """{"Pending":true}""", token);
                if (fixture.PlayerQueries == 20) cancel.Cancel();
                return Task.CompletedTask;
            }
        };
        await Expect<OperationCanceledException>(() => importer.ImportAsync(Account, Session, oldProfile, null, cancel.Token));
        var published = SteamProfileStore.Read(directory)!;
        Check(published.DisplayName == "Anterior" && published.Games.Single().PlaytimeMinutes == 200 &&
            !StateStorage.Exists(Path.Combine(directory, "game-history.json")), "Lote parcial publicado no perfil.");
        writer = OpenWriter();
        var checkpoint = writer.ReadStage();
        Check(checkpoint?.Games.Count == 22 && checkpoint.Games.Count(x => x.AchievementsCheckedUtc.HasValue) == 20,
            "Importação interrompida perdeu o lote ou jogo compartilhado não instalado.");
        Check(checkpoint!.PendingAppIds.Order().SequenceEqual(new int[] { 21, 555 }), "IDs pendentes perdidos.");
        await Expect<InvalidDataException>(() => Task.Run(() => writer.Commit(checkpoint, "{}", default)));
        active = false;
        await Expect<OperationCanceledException>(() => Task.Run(() => writer.Stage(checkpoint, "{}", default)));
        active = true;
        foreach (var item in checkpoint.Games.Where(g => g.AchievementsCheckedUtc.HasValue))
            item.AchievementsCheckedUtc = DateTimeOffset.UtcNow.AddDays(-2);
        writer.Stage(checkpoint, "{}", default);
        fixture.PlayerQueries = 0;
        var restored = await new SteamWebApiClient(steamHttp) { Resume = true }.ImportAsync(Account, Session, writer.ReadStage(), null, default);
        Check(fixture.PlayerQueries == 2 && restored.Games.Single(g => g.AppId == 555).PlaytimeMinutes == 120,
            "A retomada consultou os jogos concluídos ou perdeu as horas do jogo compartilhado.");
        StateStorage.WriteAllText(Path.Combine(directory, "games.json"), JsonSerializer.Serialize(new GameModel[] {
            new() { Id = "local-1", Name = "Título local", LaunchUrl = "steam://run/1", TotalPlaytimeMinutes = 670 }
        }));
        writer.Commit(restored, """{"Pending":false}""", default);
        Check(writer.ReadStage() == null && SteamProfileStore.Read(directory)?.Games.Count == 22,
            "O resultado final não publicou o lote por inteiro.");
        var rows = writer.ReadLocal();
        Check(rows.Library.Single().Name == "Título local" && rows.History.Single(h => h.SteamAppId == 1).TotalPlaytimeMinutes == 670,
            "Uma edição local durante a sincronização foi perdida.");
        SteamProfileStore.Disconnect(directory, sessionRevision);
        await Expect<OperationCanceledException>(() => Task.Run(() => writer.Commit(restored, "{}", default)));
        var library = new List<GameModel>
        {
            new() { Id = "other", Name = "Jogo 1", TotalPlaytimeMinutes = 9000 },
            new() { Id = "renamed", Name = "Outro título", LaunchUrl = "steam://run/1", TotalPlaytimeMinutes = 8 },
            new() { Id = "conflict", Name = "Jogo 1", LaunchUrl = "steam://run/1", LocalSteamAppId = 99, TotalPlaytimeMinutes = 9999 }
        };
        var history = new List<GameHistoryEntry>();
        for (int i = 0; i < 25; i++) SteamHistoryImport.Apply(restored, history, library);
        Check(history.Count == 22 && history.Single(h => h.SteamAppId == 1).TotalPlaytimeMinutes == 492 &&
            library[0].TotalPlaytimeMinutes == 9000 && library[1].TotalPlaytimeMinutes == 492 && library[2].TotalPlaytimeMinutes == 9999,
            "Renomear ou trocar o ID da biblioteca transferiu ou multiplicou horas.");
        Console.WriteLine("PASS Steam OpenID, autorização, retomada em lotes e isolamento entre jogos.");
    }
}
