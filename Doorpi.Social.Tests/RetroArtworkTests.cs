using Doorpi;
using Doorpi.Social;
using Doorpi.Storage;
using System.Text.Json;

static class RetroArtworkTests
{
    internal static void Run(string folder, Action<bool, string> check)
    {
        var now = DateTimeOffset.UtcNow;
        var game = new RetroGame(44, "Órbita - Edição 2", 12, "PlayStation", 1, 1, 0, now, []);
        var match = new IgdbGame(88, "Orbita: Edicao 2", "co42", ["sc42"], 1999, ["PlayStation"]);
        var wrong = match with { Id = 90, Platforms = ["PlayStation 2"], RatingCount = 1000 };
        check(RetroArtworkMatch.Resolve(game, [wrong, match]) == match, "Plataforma específica prevalece sobre popularidade");
        check(RetroArtworkMatch.Resolve(game, [match, match with { Id = 90 }]) == null, "Homônimos da mesma plataforma não têm ID automático");
        check(RetroArtworkMatch.Resolve(game, [wrong, match with { Platforms = null }]) == null, "Plataforma ausente ou diferente não identifica jogo");
        check(RetroArtworkMatch.Resolve(game with { ConsoleId = 999 }, [match]) == null, "Console desconhecido não herda ID");
        check(RetroArtworkMatch.Resolve(game, [match with { Name = "Orbita: Edicao 2+" }, match with { Name = "Orbita" }]) == null,
            "Versão e edição não são descartadas na pesquisa");
        check(RetroArtworkMatch.Resolve(game with { Title = "~Hack~ " + game.Title }, [match]) == null, "Hack não herda o ID do original");

        const string grid = "https://cdn2.steamgriddb.com/grid/42.png";
        const string sg = """{"success":true,"data":[{"id":3,"name":"Orbita"},{"id":22,"name":"Orbita: Edicao 2","release_date":915148800}]}""";
        check(RetroArtworkMatch.SteamGridId(sg, game.Title, 1999) == 22, "SteamGridDB seleciona nome exato sem escolher o primeiro");
        check(RetroArtworkMatch.SteamGridId(sg, game.Title, 2011) == 0, "SteamGridDB rejeita ano de outra edição");
        check(RetroArtworkMatch.SteamGridId(sg.Replace("\"Orbita\"", "\"Orbita: Edicao 2\""), game.Title, 1999) == 0,
            "SteamGridDB rejeita resultados ambíguos");
        var item = RetroArtworkMatch.Create(game, match, true, grid, now, null, false, false);
        check(item.Image == grid && item.IgdbId == 88, "Arte SteamGridDB não impede a identificação pelo IGDB");
        check(!item.ValidFor(game with { ConsoleId = 21 }) && !item.ValidFor(game with { Title = "Outro jogo" }),
            "Cache não é reutilizado após mudança de plataforma ou título");
        var cover = RetroArtworkMatch.Create(game, match, false, grid, now, item, false, false);
        check(cover.Image.EndsWith("/co42.jpg") && cover.IgdbId == 88, "Sem chave SteamGridDB usa a capa IGDB");
        var fallback = RetroArtworkMatch.Create(game, match with { Cover = null }, true, "https://steamgriddb.com.evil.example/x", now, null, false, false);
        check(fallback.Image.EndsWith("/sc42.jpg"), "Domínio inválido usa a paisagem IGDB");
        var unknown = RetroArtworkMatch.Create(game, null, true, grid, now, null, false, false);
        check(unknown.IgdbId == 0 && unknown.Image == grid, "Arte SteamGridDB isolada não comprova ID");
        var retry = RetroArtworkMatch.Create(game, null, true, null, now, item, true, true);
        check(retry.IgdbId == item.IgdbId && retry.Image == grid && retry.RetryAfter < item.RetryAfter && retry.RetryAfter > now,
            "Indisponibilidade temporária preserva cache e programa nova tentativa");
        check(RetroArtworkMatch.Create(game, null, true, null, now, item, false, true).IgdbId == 0,
            "Busca IGDB ambígua invalida o ID mesmo quando o SteamGridDB falha");

        var path = Path.Combine(folder, "retro-art.json");
        var source = Path.Combine(folder, "retro-local.json");
        var writes = new Dictionary<string, string?> { [path] = JsonSerializer.Serialize(new Dictionary<int, RetroArtworkMatch> { [game.Id] = item }) };
        var revisions = StateStorage.ReadRevisions([path, source]);
        StateStorage.WriteBatchIfRevision(writes, revisions);
        check(!File.Exists(path) && JsonSerializer.Deserialize<Dictionary<int, RetroArtworkMatch>>(StateStorage.ReadAllText(path))![game.Id] == item,
            "Capas do perfil em SQLite");
        try { StateStorage.WriteBatchIfRevision(writes, revisions); throw new Exception("Cache sobrescrito por tarefa obsoleta"); }
        catch (StorageConflictException) { check(true, "Revisão de cache respeitada"); }
        revisions = StateStorage.ReadRevisions([path, source]);
        StateStorage.WriteAllText(source, "{}");
        try { StateStorage.WriteBatchIfRevision(writes, revisions); throw new Exception("Origem alterada aceita"); }
        catch (StorageConflictException) { check(true, "Revisão da coleção respeitada"); }
    }
}
