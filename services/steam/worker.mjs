import { digest, loginURL, randomId, steamQuery, uniqueFields, validId, verifySteam } from './protocol.mjs';

const minute = 60_000;
const day = 1440 * minute;
const dailyBudget = 70_000;
const accountBudget = 2_000;
const pacedAfter = 1_000;
const linkDuration = 10 * minute;
const sessionDuration = 90 * day;

const secure = {
    'Cache-Control': 'no-store',
    'Referrer-Policy': 'no-referrer',
    'X-Content-Type-Options': 'nosniff',
    'Content-Security-Policy': "default-src 'none'; style-src 'unsafe-inline'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'",
};
const json = (data, status = 200) => Response.json(data, { status, headers: secure });
const failure = (status, code) => json({ code }, status);
const limited = seconds => new Response(null, { status: 429, headers: { ...secure, 'Retry-After': String(seconds) } });
const expired = () => failure(410, 'link_expired');
const invalid = () => failure(400, 'invalid_request');
const denied = () => failure(401, 'session_required');

function screen(status, title, detail, headers = {}) {
    // Only local UI strings appear in the callback. No Steam data goes into the document.
    const html = '<!doctype html><html lang="pt-BR"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">' +
        '<title>Steam · Doorpi</title><style>*{box-sizing:border-box}body{margin:0;color:#f6f8ff;background:radial-gradient(ellipse at 20% 0,#233d61,#0c1425 70%);' +
        'font:1.15rem/1.5 system-ui,sans-serif;display:grid;place-items:center;min-height:100svh}main{max-width:34rem;padding:2rem}' +
        'p{color:#ced9ee}h1{line-height:1.18;font-weight:500;font-size:clamp(2rem,7vw,3rem)}</style><main>' +
        '<strong>Doorpi · Steam</strong><h1>' + title + '</h1><p>' + detail + '</p></main></html>';
    return new Response(html, { status, headers: { ...secure, 'Content-Type': 'text/html; charset=utf-8', ...headers } });
}

function browserError() {
    return screen(400, 'Não foi possível confirmar a conta', 'Volte ao Doorpi e inicie a conexão com a Steam novamente.');
}

async function body(request) {
    if (request.headers.get('Content-Type')?.split(';')[0].trim().toLowerCase() !== 'application/json' ||
        Number(request.headers.get('Content-Length')) > 1024 || !request.body) return null;
    const reader = request.body.getReader();
    let size = 0, data = '';
    for (;;) {
        const { done, value } = await reader.read();
        if (done) break;
        size += value.byteLength;
        if (size > 1024) { await reader.cancel(); return null; }
        data += String.fromCharCode(...value);
    }
    try { return JSON.parse(data); } catch { return null; }
}

function configured(env) {
    return /^[0-9a-fA-F]{32}$/.test(env.STEAM_API_KEY || '');
}

function readCookie(request, name) {
    return request.headers.get('Cookie')?.split(';').map(part => part.trim()).find(part => part.startsWith(name + '='))?.slice(name.length + 1);
}

// All database transitions use synchronous SQLite calls inside one Durable Object.
// No asynchronous work is performed between checking a state and committing it.
export class SteamAccounts {
    constructor(ctx, env) {
        this.storage = ctx.storage;
        this.sql = ctx.storage.sql;
        this.env = env;
        this.sql.exec(
            'CREATE TABLE IF NOT EXISTS links (id TEXT PRIMARY KEY, challenge TEXT NOT NULL, browser TEXT, steam TEXT, expires INTEGER NOT NULL);' +
            'CREATE INDEX IF NOT EXISTS links_expiry ON links(expires);' +
            'CREATE TABLE IF NOT EXISTS nonces (nonce TEXT PRIMARY KEY, expires INTEGER NOT NULL);' +
            'CREATE INDEX IF NOT EXISTS nonces_expiry ON nonces(expires);' +
            'CREATE TABLE IF NOT EXISTS sessions (hash TEXT PRIMARY KEY, steam TEXT NOT NULL, expires INTEGER NOT NULL);' +
            'CREATE INDEX IF NOT EXISTS sessions_expiry ON sessions(expires);' +
            'CREATE TABLE IF NOT EXISTS quota (date INTEGER PRIMARY KEY, calls INTEGER NOT NULL);' +
            'CREATE TABLE IF NOT EXISTS account_quota (steam TEXT PRIMARY KEY, date INTEGER NOT NULL, calls INTEGER NOT NULL) WITHOUT ROWID;'
        );
    }

    one(query, ...bindings) {
        return this.sql.exec(query, ...bindings).toArray()[0];
    }

    async cleanupLater() {
        if (await this.storage.getAlarm() === null) await this.storage.setAlarm(Date.now() + 30 * minute);
    }

    async alarm() {
        const now = Date.now();
        for (const table of ['links', 'nonces', 'sessions']) {
            this.sql.exec('DELETE FROM ' + table + ' WHERE expires <= ?', now);
        }
        this.sql.exec('DELETE FROM quota WHERE date < ?', Math.floor(now / day));
        this.sql.exec('DELETE FROM account_quota WHERE date < ?', Math.floor(now / day));
        if (this.one('SELECT 1 FROM links UNION ALL SELECT 1 FROM sessions UNION ALL SELECT 1 FROM nonces LIMIT 1'))
            await this.storage.setAlarm(now + 30 * minute);
    }

    async start(request) {
        const data = await body(request);
        if (!validId(data?.challenge) || Object.keys(data).length !== 1) return invalid();
        const id = randomId();
        this.sql.exec('INSERT INTO links (id, challenge, expires) VALUES (?,?,?)', id, data.challenge, Date.now() + linkDuration);
        await this.cleanupLater();
        return json({ id, url: this.env.ORIGIN + '/v1/link/open?id=' + id });
    }

    async browser(request, url) {
        const params = url.searchParams;
        const id = params.get('id');
        if (!validId(id) || !uniqueFields(params)) return browserError();
        const link = this.one('SELECT * FROM links WHERE id=? AND expires>? AND steam IS NULL', id, Date.now());
        if (!link) return browserError();
        const callback = this.env.ORIGIN + '/v1/link/callback?id=' + id;
        const cookie = '__Host-doorpi-' + id;
        const attributes = '; Secure; HttpOnly; Path=/; SameSite=Lax';
        if (url.pathname === '/v1/link/open') {
            if (params.size !== 1) return browserError();
            const proof = randomId();
            const hash = await digest(proof);
            const opened = this.one('UPDATE links SET browser=? WHERE id=? AND expires>? AND steam IS NULL RETURNING id', hash, id, Date.now());
            if (!opened) return browserError();
            return new Response(null, { status: 302, headers: { ...secure,
                'Set-Cookie': cookie + '=' + proof + '; Max-Age=600' + attributes,
                Location: loginURL(callback, this.env.ORIGIN),
            } });
        }

        const proof = readCookie(request, cookie);
        if (!validId(proof) || await digest(proof) !== link.browser) return browserError();
        const clear = { 'Set-Cookie': cookie + '=; Max-Age=0' + attributes };
        if (params.get('openid.mode') === 'cancel') {
            this.sql.exec("UPDATE links SET steam='' WHERE id=? AND browser=? AND steam IS NULL", id, link.browser);
            return screen(200, 'Conexão cancelada', 'Volte ao Doorpi para tentar novamente.', clear);
        }
        const assertion = await verifySteam(params, callback, Date.now());
        if (!assertion) return browserError();
        const now = Date.now();
        const accepted = this.storage.transactionSync(() => {
            const once = this.one('INSERT OR IGNORE INTO nonces (nonce, expires) VALUES (?,?) RETURNING nonce',
                assertion.nonce, now + linkDuration);
            return once && this.one('UPDATE links SET steam=? WHERE id=? AND browser=? AND expires>? AND steam IS NULL RETURNING id',
                assertion.steamId, id, link.browser, now);
        });
        if (!accepted) return browserError();
        return screen(200, 'Conta confirmada', 'Volte ao Doorpi para acompanhar a importação. Você pode fechar esta página.', clear);
    }

    async poll(request) {
        const data = await body(request);
        if (!validId(data?.id) || !validId(data?.verifier) || Object.keys(data).length !== 2) return invalid();
        const challenge = await digest(data.verifier);
        const link = this.one('SELECT steam FROM links WHERE id=? AND challenge=? AND expires>?', data.id, challenge, Date.now());
        if (!link) return expired();
        if (link.steam === null) return json({ pending: true }, 202);
        if (link.steam === '') return failure(403, 'link_denied');
        const token = randomId();
        const hash = await digest(token);
        const now = Date.now();
        const session = this.storage.transactionSync(() => {
            const result = this.one('DELETE FROM links WHERE id=? AND challenge=? AND expires>? AND steam=? RETURNING steam',
                data.id, challenge, now, link.steam);
            if (!result) return false;
            this.sql.exec('INSERT INTO sessions (hash, steam, expires) VALUES (?,?,?)', hash, result.steam, now + sessionDuration);
            return true;
        });
        return session ? json({ steamId: link.steam, token }) : expired();
    }

    async api(request, url) {
        const token = /^Bearer ([A-Za-z0-9_-]{43})$/.exec(request.headers.get('Authorization') || '')?.[1];
        if (!token) return denied();
        const hash = await digest(token);
        if (url.pathname === '/v1/disconnect') {
            this.sql.exec('DELETE FROM sessions WHERE hash=?', hash);
            return new Response(null, { status: 204, headers: secure });
        }
        const session = this.one('SELECT steam FROM sessions WHERE hash=? AND expires>?', hash, Date.now());
        if (!session) return denied();
        const target = steamQuery(url.pathname, url.searchParams, session.steam);
        if (!target) return invalid();
        const cache = target.shared ? globalThis.caches?.default : null;
        const cacheKey = cache && new Request(this.env.ORIGIN + '/cache' + target.url.pathname + target.url.search);
        if (cache) {
            const hit = await cache.match(cacheKey);
            if (hit) return result(hit.body);
        }
        const now = Date.now();
        // All sessions share one Durable Object. No await between reading and
        // reserving a call. Rebuild the daily total after eviction or midnight.
        const date = Math.floor(now / day);
        const reset = Math.ceil((day - now % day) / 1000);
        if (this.usageDate !== date) {
            this.usage = this.one('SELECT COALESCE(SUM(calls),0) AS n FROM account_quota WHERE date=?', date).n;
            this.usageDate = date;
        }
        // Include calls consumed by the previous version on the deployment day.
        const total = this.usage + (this.one('SELECT calls FROM quota WHERE date=?', date)?.calls ?? 0);
        const calls = this.one('SELECT calls FROM account_quota WHERE steam=? AND date=?', session.steam, date)?.calls ?? 0;
        const paced = calls >= pacedAfter || total >= dailyBudget * .8;
        if (calls >= accountBudget || total >= dailyBudget ||
            (total >= dailyBudget * .95 && calls >= 100)) return limited(reset);
        this.sql.exec('INSERT INTO account_quota (steam,date,calls) VALUES (?,?,?) ON CONFLICT(steam) DO UPDATE SET date=excluded.date,calls=excluded.calls',
            session.steam, date, calls + 1);
        this.usage++;

        const response = await fetch(target.url.href, {
            headers: { 'x-webapi-key': this.env.STEAM_API_KEY, Accept: 'application/json' },
            redirect: 'error', signal: AbortSignal.timeout(20_000),
        });
        if (response.status === 429) return limited(60);
        if (response.status === 403) return failure(403, 'private');
        if (target.url.pathname === '/ISteamUserStats/GetPlayerAchievements/v1/' && [400, 404, 500].includes(response.status))
            return failure(response.status, 'stats_unavailable');
        if (response.status !== 200 || !response.headers.get('content-type')?.toLowerCase().includes('application/json') ||
            Number(response.headers.get('content-length')) > 16 * 1024 * 1024) return failure(502, 'steam_unavailable');
        if (cache) {
            const cached = new Response(response.clone().body, {
                headers: { 'Content-Type': 'application/json', 'Cache-Control': 'public, max-age=86400' },
            });
            try { await cache.put(cacheKey, cached); } catch { /* Cache failure must not drop a valid response. */ }
        }
        const reply = result(response.body);
        if (paced) reply.headers.set('X-Doorpi-Paced', '1');
        return reply;
    }

    async fetch(request) {
        const url = new URL(request.url);
        switch (url.pathname) {
            case '/v1/link/start': return this.start(request);
            case '/v1/link/poll': return this.poll(request);
            case '/v1/link/open':
            case '/v1/link/callback': return this.browser(request, url);
            default: return this.api(request, url);
        }
    }
}

function result(body) {
    return new Response(body, { headers: { ...secure, 'Content-Type': 'application/json; charset=utf-8' } });
}

export default {
    async fetch(request, env) {
        const url = new URL(request.url);
        const path = url.pathname;
        if (url.origin !== env.ORIGIN || url.protocol !== 'https:' || request.url.length > 8192) return invalid();
        if (request.method === 'GET' && path === '/health') return json({ ready: configured(env) }, configured(env) ? 200 : 503);
        const post = ['/v1/link/start', '/v1/link/poll', '/v1/disconnect'].includes(path);
        const get = path.startsWith('/v1/steam/') || path === '/v1/link/open' || path === '/v1/link/callback';
        if (!(post && request.method === 'POST' && !url.search || get && request.method === 'GET'))
            return failure(404, 'not_found');
        if (!configured(env) && path !== '/v1/disconnect') return failure(503, 'not_configured');
        try {
            const ip = request.headers.get('CF-Connecting-IP') || 'unknown';
            if (!(await env.CLIENT_LIMIT.limit({ key: ip })).success) return limited(60);
            if (path === '/v1/link/start' && !(await env.LINK_LIMIT.limit({ key: ip })).success) return limited(60);
            return await env.STEAM.get(env.STEAM.idFromName('steam-v1')).fetch(request);
        } catch {
            if (path === '/v1/link/callback') return browserError();
            return failure(503, 'temporarily_unavailable');
        }
    },
};
