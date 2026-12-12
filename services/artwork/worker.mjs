import { imageId, bestBackground } from './background.mjs';

const fields = 'fields name,first_release_date,platforms.name,cover.image_id,' +
    'artworks.image_id,artworks.width,artworks.height,screenshots.image_id,screenshots.width,screenshots.height;';
function images(rows) {
    return rows.map(game => ({
        id: game.id, name: game.name,
        year: game.first_release_date ? new Date(game.first_release_date * 1000).getUTCFullYear() : 0,
        platforms: (game.platforms || []).map(platform => platform.name).filter(Boolean),
        cover: imageId(game.cover?.image_id) ? game.cover.image_id : null,
        background: bestBackground(game),
        landscapes: [...new Set([...(game.artworks || []), ...(game.screenshots || [])]
            .map(image => image.image_id).filter(imageId))].slice(0, 32)
    }));
}

export class ArtworkCatalog {
    constructor(state, env) {
        this.env = env;
        this.storage = state.storage;
        this.nextRequest = 0;
        this.pending = 0;
    }

    async token() {
        if (this.access && Date.now() < this.expires) return this.access;
        if (!this.refresh) this.refresh = this.refreshToken().finally(() => { this.refresh = null; });
        return this.refresh;
    }

    async refreshToken() {
        const stored = await this.storage.get('oauth');
        if (stored?.client === this.env.TWITCH_CLIENT_ID && stored.expires > Date.now()) {
            this.access = stored.access;
            this.expires = stored.expires;
            return this.access;
        }
        const body = new URLSearchParams({ client_id: this.env.TWITCH_CLIENT_ID,
            client_secret: this.env.TWITCH_CLIENT_SECRET, grant_type: 'client_credentials' });
        const response = await fetch('https://id.twitch.tv/oauth2/token', { method: 'POST', body, signal: AbortSignal.timeout(8000) });
        if (!response.ok) throw Error('Twitch authentication failed');
        const token = await response.json();
        this.access = token.access_token;
        this.expires = Date.now() + (token.expires_in - 60) * 1000;
        await this.storage.put('oauth', {access:this.access, expires:this.expires, client:this.env.TWITCH_CLIENT_ID});
        return this.access;
    }

    async fetch(request) {
        const title = new URL(request.url).searchParams.get('q')?.normalize('NFC').trim();
        if (!title || title.length > 160 || /[\x00-\x1f"\\;]/.test(title))
            return new Response('Invalid title', { status: 400 });
        const normalized = title.toLowerCase();
        const digest = await crypto.subtle.digest('SHA-256', new TextEncoder().encode(normalized));
        // Fixed capacity; a collision evicts the older entry and never matches another title.
        const key = 'catalog-v2:' + (new DataView(digest).getUint16(0) % 8192);
        const cached = await this.storage.get(key);
        if (cached?.version === 3 && cached.title === normalized && cached.until > Date.now()) return Response.json(cached.data);
        if (this.pending >= 8) return new Response(null, {status:429, headers:{'Retry-After':'2'}});
        this.pending++;
        try {
            const access = await this.token();
            const now = Date.now();
        const start = Math.max(now, this.nextRequest);
        if (start - now > 1800) return new Response(null, { status: 429, headers: { 'Retry-After': '2' } });
        this.nextRequest = start + Number(this.env.INTERVAL_MS || 350);
        await new Promise(resolve => setTimeout(resolve, start - now));
            const response = await fetch('https://api.igdb.com/v4/games', {
                method: 'POST', headers: { 'Client-ID': this.env.TWITCH_CLIENT_ID, Authorization: 'Bearer ' + access },
                body: fields + ' search "' + title + '"; limit 8;', signal: AbortSignal.timeout(8000)
            });
            if (!response.ok) {
                if (response.status === 401) {
                    this.access = null;
                    await this.storage.delete('oauth');
                }
                return new Response(null, { status: response.status === 429 ? 429 : 502 });
            }
            const data = images(await response.json());
            await this.storage.put(key, { version: 3, title: normalized, until: Date.now() + (data.length ? 86400000 : 900000), data });
            return Response.json(data);
        } catch {
            return new Response(null, { status: 503 });
        } finally { this.pending--; }
    }
}

export default {
    async fetch(request, env) {
        if (request.method !== 'GET' || new URL(request.url).pathname !== '/v1/games') return new Response(null, {status: 404});
        const ip = request.headers.get('CF-Connecting-IP') || 'unknown';
        const allowed = await env.CLIENT_LIMIT.limit({key:ip});
        if (!allowed.success) return new Response(null,{status:429,headers:{'Retry-After':'60'}});
        const object = env.CATALOG.get(env.CATALOG.idFromName('igdb'));
        return object.fetch(request);
    }
};
