import assert from 'node:assert/strict';
import { test } from 'node:test';
import { bestBackground } from './background.mjs';
import { ArtworkCatalog } from './worker.mjs';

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
