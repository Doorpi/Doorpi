import assert from 'node:assert/strict';
import { test } from 'node:test';
import { bestBackground } from './background.mjs';
import { ArtworkCatalog, normalizeTitle, rankGames, relaxedQueries } from './worker.mjs';

const image = (image_id, width, height) => ({ image_id, width, height });

test('highest usable resolution wins, with stable artwork precedence for ties', () => {
    const artworks = [image('small', 800, 450), image('wide', 5120, 900), image('poster', 5000, 7000)];
    const screenshots = [image('full', 1920, 1080), image('4k', 3840, 2160)];
    assert.equal(bestBackground({artworks, screenshots}).imageId, '4k');
    artworks.push(image('large', 10681, 7874));
    assert.equal(bestBackground({artworks, screenshots}).imageId, '4k');
    artworks.push(image('preferred', 3840, 2160), image('same', 3840, 2160));
    assert.equal(bestBackground({artworks, screenshots}).imageId, 'preferred');
});

test('invalid IDs, unknown dimensions and vertical images are not ranked', () => {
    assert.equal(bestBackground({}), null);
    assert.equal(bestBackground({artworks: [image('../', 4000, 3000), image('unknown'), image('flat', 100, 0),
        image('portrait', 900, 1000), image('invalid', '4000', 2000)]}), null);
});

test('the main game outranks track packs and modules with more ratings', () => {
    const rows = [
        { id: 30, name: 'Guitar Hero III: Legends of Rock - Track Pack 2', game_type: 1, total_rating_count: 9000 },
        { id: 10, name: 'Guitar Hero III: Legends of Rock', game_type: 0, total_rating_count: 900 },
        { id: 20, name: 'Guitar Hero III: Legends of Rock (Wii)', game_type: 0, total_rating_count: 10 },
        { id: 40, name: 'Guitar Hero: Aerosmith', game_type: 0, total_rating_count: 4000 }
    ];
    assert.equal(rankGames('Guitar Hero III', rows)[0].id, 10);
    assert.equal(rankGames('Guitar Hero III', rows).length, 3);
    // Se a resposta só tinha DLCs, ainda devolvemos as suspeitas em vez de vazio.
    assert.equal(rankGames('Guitar Hero III', [rows[0]])[0].id, 30);
});

test('typo-tolerant search keeps the obvious game first and relaxes long titles', () => {
    const rows = [
        { id: 1, name: 'The Legend of Zelda: Ocarina of Time', game_type: 0, total_rating_count: 2000 },
        { id: 2, name: 'The Legend of Zelda: Majora’s Mask', game_type: 0, total_rating_count: 1500 }
    ];
    assert.equal(rankGames('the legend of zelda ocarina of teme', rows)[0].id, 1);
    assert.deepEqual(relaxedQueries('Guitar Hero III Legends of Rock').slice(0, 2),
        ['Guitar Hero III Legends of', 'Hero III Legends of Rock']);
    assert.equal(normalizeTitle('  Pokémon: Let’s Go, Pikachu!  '), 'pokemon lets go pikachu');
});

test('one IGDB query, ranking before the gallery cutoff and cache reuse', async t => {
    const game = { id: 7, name: 'Demo', cover: image('cover', 600, 900),
        artworks: Array.from({length: 32}, (_, i) => image('art' + i, 1280, 720)),
        screenshots: [image('best', 3840, 2160)] };
    const storage = new Map();
    storage.put = storage.set;
    const catalog = new ArtworkCatalog({ storage }, {});
    catalog.token = async () => 'test';
    const fetch = t.mock.method(globalThis, 'fetch', async (_, options) => {
        for (const field of ['artworks.width', 'artworks.height', 'screenshots.width', 'screenshots.height'])
            assert.ok(options.body.includes(field));
        return Response.json([game]);
    });
    const request = new Request('https://example.test/v1/games?q=Demo');
    const [result] = await (await catalog.fetch(request)).json();
    assert.deepEqual(result.background, { imageId: 'best', width: 3840, height: 2160 });
    assert.equal(result.cover, 'cover');
    assert.deepEqual(result.landscapes, game.artworks.map(a => a.image_id));
    assert.deepEqual(await (await catalog.fetch(request)).json(), [result]);
    assert.equal(fetch.mock.callCount(), 1);
    // The same bounded slot can contain a pre-dimensions entry for up to 24 hours.
    delete [...storage.values()][0].version;
    assert.deepEqual(await (await catalog.fetch(request)).json(), [result]);
    assert.equal(fetch.mock.callCount(), 2);
});
