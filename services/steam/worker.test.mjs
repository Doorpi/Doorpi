import { test } from 'node:test';
import assert from 'node:assert/strict';
import { DatabaseSync } from 'node:sqlite';
import worker, { SteamAccounts } from './worker.mjs';
import { randomId, digest, validId, steamQuery } from './protocol.mjs';

const origin = 'https://doorpi-steam.test';
const account = '76561198000000001';
const endpoint = 'https://steamcommunity.com/openid/login';
const makeNonce = () => new Date().toISOString().slice(0,19) + 'Z' + randomId();

function fixture(t) {
    const db = new DatabaseSync(':memory:');
    const originalCache = globalThis.caches;
    const originalFetch = globalThis.fetch;
    const cache = new Map(), calls = [];
    const storage = {
        sql: {
            exec(query, ...args) {
                if (query.startsWith('CREATE TABLE')) { db.exec(query); return; }
                const rows = db.prepare(query).all(...args);
                return { toArray: () => rows };
            },
        },
        transactionSync(run) {
            db.exec('BEGIN');
            try { const result = run(); db.exec('COMMIT'); return result; }
            catch (e) { db.exec('ROLLBACK'); throw e; }
        },
        alarm: null,
        async getAlarm() { return this.alarm; },
        async setAlarm(at) { this.alarm = at; },
    };
    const limit = { limit: async () => ({ success: true }) };
    const env = {
        STEAM_API_KEY: 'a'.repeat(32), ORIGIN: origin, CLIENT_LIMIT: limit, LINK_LIMIT: limit,
        STEAM: { get: () => instance, idFromName: name => name },
    };
    const instance = new SteamAccounts({ storage }, env);
    t.after(() => { db.close(); globalThis.fetch = originalFetch; globalThis.caches = originalCache; });
    globalThis.caches = { default: {
        match: async request => cache.get(request.url)?.clone(),
        put: async (request, response) => cache.set(request.url, response),
    } };
    globalThis.fetch = async (url, init) => {
        calls.push({ url, init });
        if (url === endpoint) return new Response('ns:http://specs.openid.net/auth/2.0\nis_valid:true\n');
        return Response.json({ response: { game_count: 1, games: [{ appid: 123, playtime_forever: 492 }] } });
    };
    const send = (path, options = {}) => worker.fetch(new Request(new URL(path, origin), options), env);
    const post = (path, data) => send(path, { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(data) });
    const start = async () => {
        const verifier = randomId();
        const response = await post('/v1/link/start', { challenge: await digest(verifier) });
        assert.equal(response.status, 200);
        const { id, url } = await response.json();
        assert.ok(validId(id));
        assert.equal(url, origin + '/v1/link/open?id=' + id);
        assert.ok(!url.includes(verifier));
        const poll = () => post('/v1/link/poll', { id, verifier });
        const open = async () => {
            const begin = await send(url);
            assert.equal(begin.status, 302);
            const cookie = begin.headers.get('Set-Cookie').split(';')[0];
            const login = new URL(begin.headers.get('Location'));
            assert.equal(login.origin + login.pathname, endpoint);
            assert.equal(login.searchParams.get('openid.realm'), origin + '/');
            const redirect = login.searchParams.get('openid.return_to');
            assert.equal(redirect, origin + '/v1/link/callback?id=' + id);
            const params = {
                ns: 'http://specs.openid.net/auth/2.0', mode: 'id_res', op_endpoint: endpoint,
                claimed_id: 'https://steamcommunity.com/openid/id/' + account,
                identity: 'https://steamcommunity.com/openid/id/' + account,
                signed: 'signed,op_endpoint,claimed_id,identity,return_to,response_nonce,assoc_handle',
                response_nonce: makeNonce(), return_to: redirect, assoc_handle: 'test', sig: 'fixture==',
            };
            return (changes, extra = '') => {
                const target = new URL(redirect);
                for (const [key, value] of Object.entries({ ...params, ...changes })) target.searchParams.append('openid.' + key, value);
                return send(target.href + extra, { headers: { cookie } });
            };
        };
        const callback = await open();
        return { id, poll, open, callback };
    };
    const link = async () => {
        const { callback, poll } = await start();
        assert.equal((await callback()).status, 200);
        const pollResponse = await poll();
        assert.equal(pollResponse.status, 200);
        const { steamId, token } = await pollResponse.json();
        assert.equal(steamId, account);
        assert.ok(validId(token));
        return async path => send(path, {
            method: path === '/v1/disconnect' ? 'POST' : 'GET', headers: { Authorization: 'Bearer ' + token },
        });
    };
    return { send, post, start, link, calls, env, db, cache, instance, storage };
}

test('OpenID confirma a conta e consome o vínculo uma única vez', async t => {
    const { start, post, calls, db, storage } = fixture(t);
    const { callback, poll, id } = await start();
    assert.equal((await poll()).status, 202);
    const result = await callback();
    assert.equal(result.status, 200);
    assert.equal(result.headers.get('Cache-Control'), 'no-store');
    assert.equal((await result.text()).includes(account), false);
    assert.equal(calls[0].url, endpoint);
    assert.equal(calls[0].init.method, 'POST');
    assert.equal(calls[0].init.body.get('openid.mode'), 'check_authentication');
    assert.ok(!calls[0].init.body.has('id'));
    assert.ok(!calls[0].init.headers);
    assert.equal((await callback()).status, 400);
    assert.equal((await post('/v1/link/poll', { id, verifier: randomId() })).status, 410);
    const pair = await Promise.all([poll(), poll()]);
    assert.deepEqual(pair.map(r => r.status).sort(), [200,410]);
    const { token, steamId } = await pair.find(r => r.status === 200).json();
    assert.equal(steamId, account);
    const row = db.prepare('SELECT * FROM sessions').get();
    assert.equal(row.hash, await digest(token));
    assert.ok(row.expires > Date.now() + 89 * 86400000);
    assert.ok(storage.alarm > Date.now());
});

test('Verifica identidade, campos assinados, navegador, nonce e confirmação do provedor', async t => {
    const { start, calls } = fixture(t);
    const first = await start();
    for (const change of [
        { op_endpoint: 'https://example.test' }, { claimed_id: 'https://example.test' },
        { identity: 'https://steamcommunity.com/openid/id/76561198000000000' },
        { return_to: origin + '/v1/link/callback?id=other' }, { signed: 'op_endpoint,identity' },
        { response_nonce: '1999-01-01T01:01:01Ztest' }, { ns: 'wrong' }, { sig: '' },
    ]) assert.equal((await first.callback(change)).status, 400);
    assert.equal((await first.callback({}, '&openid.mode=id_res')).status, 400);
    const fresh = await first.open();
    assert.equal((await first.callback()).status, 400);
    assert.equal(calls.length, 0);
    const nonce = makeNonce();
    assert.equal((await fresh({ response_nonce: nonce })).status, 200);
    const second = await start();
    assert.equal((await second.callback({ response_nonce: nonce })).status, 400);
    globalThis.fetch = async () => new Response('is_valid:false\n');
    assert.equal((await second.callback()).status, 400);
    assert.equal((await second.poll()).status, 202);
    assert.equal((await second.callback({ mode: 'cancel' })).status, 200);
    assert.equal((await second.poll()).status, 403);
});

test('API da Steam limita métodos, parâmetros e acesso ao perfil confirmado', async t => {
    const { send, link, calls, env, cache } = fixture(t);
    const path = '/v1/steam/IPlayerService/GetOwnedGames/v1/?steamid=' + account;
    assert.equal((await send(path)).status, 401);
    const call = await link();
    for (const query of [path + '&steamid=' + account, path.slice(0,-1) + '2', path + '&key=other',
        path.replace('/GetOwnedGames/', '/notAllowed/'), path + '&appids_filter[0]=-1']) {
        assert.equal((await call(query)).status, 400);
    }
    const result = await call(path + '&include_appinfo=true&include_played_free_games=true&appids_filter[0]=123');
    assert.equal(result.status, 200);
    assert.equal((await result.json()).response.games[0].playtime_forever, 492);
    assert.equal(calls.length, 2);
    const { url, init } = calls[1];
    assert.ok(!url.includes(env.STEAM_API_KEY));
    assert.equal(new URL(url).origin, 'https://api.steampowered.com');
    assert.equal(new URL(url).searchParams.get('include_family_licenses'), '1');
    assert.equal(new URL(url).searchParams.get('skip_unvetted_apps'), '0');
    assert.equal(init.headers['x-webapi-key'], env.STEAM_API_KEY);
    assert.equal(init.redirect, 'error');
    assert.equal(cache.size, 0);
    for (const item of [
        'ISteamUser/GetPlayerSummaries/v2?steamids=' + account,
        'IPlayerService/GetRecentlyPlayedGames/v1?steamid=' + account,
        'ISteamUserStats/GetPlayerAchievements/v1?steamid=' + account + '&appid=123&l=portuguese',
        'ISteamUserStats/GetSchemaForGame/v2?appid=123',
        'ISteamUserStats/GetGlobalAchievementPercentagesForApp/v2?gameid=123',
    ]) assert.equal((await call('/v1/steam/' + item)).status, 200);
    assert.equal(cache.size, 2);
    assert.equal((await call('/v1/steam/ISteamUserStats/GetSchemaForGame/v2?appid=123')).status, 200);
    assert.equal(calls.length, 7);
    assert.equal((await call('/v1/disconnect')).status, 204);
    assert.equal((await call(path)).status, 401);
    assert.equal((await call('/v1/steam/ISteamUserStats/GetSchemaForGame/v2?appid=123')).status, 401);
    assert.equal(steamQuery('/v1/steam/ISteamUser/GetPlayerSummaries/v2', new URLSearchParams('steamids=' + account + ',1'), account), null);
});

test('Cota por conta persiste ao trocar sessão e o cache não consome chamadas', async t => {
    const { link, db, calls, instance } = fixture(t);
    const first = await link();
    const path = '/v1/steam/IPlayerService/GetOwnedGames/v1?steamid=' + account;
    const schema = '/v1/steam/ISteamUserStats/GetSchemaForGame/v2?appid=123';
    await first(schema);
    db.exec('UPDATE account_quota SET calls=1000');
    assert.equal((await first(path)).headers.get('X-Doorpi-Paced'), '1');
    db.exec('UPDATE account_quota SET calls=2000');
    const second = await link();
    const count = calls.length;
    const paused = await second(path);
    assert.equal(paused.status, 429);
    assert.ok(Number(paused.headers.get('Retry-After')) > 0);
    assert.equal((await first(schema)).status, 200);
    assert.equal(calls.length, count);
    db.exec('UPDATE account_quota SET calls=66500');
    instance.usageDate = null;
    assert.equal((await first(path)).status, 429);
    db.exec('UPDATE account_quota SET date=date-1');
    instance.usageDate = null;
    assert.equal((await second(path)).status, 200);
    assert.equal(db.prepare('SELECT calls FROM account_quota').get().calls, 1);
});

test('Expiração, limites e erros não expõem credenciais', async t => {
    const { send, start, link, db, instance, post, env } = fixture(t);
    const path = '/v1/steam/IPlayerService/GetOwnedGames/v1?steamid=' + account;
    assert.equal((await post('/v1/link/start', { challenge: 'a'.repeat(1500) })).status, 400);
    assert.equal((await send('https://elsewhere.test/health')).status, 400);
    const { poll, callback } = await start();
    db.exec('UPDATE links SET expires=0');
    assert.equal((await poll()).status, 410);
    assert.equal((await callback()).status, 400);
    const call = await link();
    for (const status of [400,404,500]) {
        globalThis.fetch = async () => new Response(null, { status });
        assert.equal((await call('/v1/steam/ISteamUserStats/GetPlayerAchievements/v1?steamid=' + account + '&appid=123')).status, status);
    }
    for (const [status, expected] of [[403,403], [429,429], [401,502], [500,502]]) {
        globalThis.fetch = async () => new Response(env.STEAM_API_KEY, { status });
        const response = await call(path);
        assert.equal(response.status, expected);
        assert.equal((await response.text()).includes(env.STEAM_API_KEY), false);
    }
    db.prepare('INSERT OR REPLACE INTO quota(date,calls) VALUES (?,70000)').run(Math.floor(Date.now()/86400000));
    assert.equal((await call(path)).status, 429);
    db.exec('UPDATE sessions SET expires=0');
    assert.equal((await call(path)).status, 401);
    await instance.alarm();
    assert.equal(db.prepare('SELECT count(*) AS n FROM sessions').get().n, 0);
    assert.equal(db.prepare('SELECT count(*) AS n FROM links').get().n, 0);
    env.LINK_LIMIT = { limit: async () => ({ success: false }) };
    assert.equal((await post('/v1/link/start', { challenge: randomId() })).status, 429);
    env.CLIENT_LIMIT = env.LINK_LIMIT;
    assert.equal((await call(path)).status, 429);
    env.STEAM_API_KEY = '';
    assert.equal((await send('/health')).status, 503);
    assert.equal((await call(path)).status, 503);
});
