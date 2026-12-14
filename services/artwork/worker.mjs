import { imageId, bestBackground } from './background.mjs';

const fields = 'fields name,first_release_date,platforms.name,game_type,total_rating_count,cover.image_id,' +
    'artworks.image_id,artworks.width,artworks.height,screenshots.image_id,screenshots.width,screenshots.height;';

// A mesma lógica da busca do Doorpi Social: pedir candidatos suficientes,
// descartar DLCs/mods/bundles e reordenar por nome + popularidade. Com
// "limit 8" o IGDB podia devolver só pacotes de músicas e esconder o jogo
// principal, como em "Guitar Hero III".
const searchCandidateLimit = 50;
const resultLimit = 24;
const maxRelaxedSearches = 6;
const nonCatalogTypes = new Set([1, 2, 3, 5, 6, 7, 13, 14]);
const searchStopwords = new Set([
    'a', 'o', 'as', 'os', 'e', 'de', 'da', 'do', 'das', 'dos',
    'the', 'of', 'and', 'in', 'on', 'to', 'for', 'an', 'at', 'by'
]);

export function normalizeTitle(value) {
    return String(value || '').toLowerCase().normalize('NFD')
        .replace(/\p{Mn}|['’]/gu, '').replace(/[^\p{L}\p{N}]+/gu, ' ').trim();
}

function editDistance(left, right) {
    const a = [...left], b = [...right];
    if (a.length === 0) return b.length;
    if (b.length === 0) return a.length;
    let previousPrevious = new Array(b.length + 1).fill(0);
    let previous = Array.from({ length: b.length + 1 }, (_, index) => index);
    let current = new Array(b.length + 1).fill(0);
    for (let i = 1; i <= a.length; i++) {
        current[0] = i;
        for (let j = 1; j <= b.length; j++) {
            const cost = a[i - 1] === b[j - 1] ? 0 : 1;
            current[j] = Math.min(current[j - 1] + 1, previous[j] + 1, previous[j - 1] + cost);
            if (i > 1 && j > 1 && a[i - 1] === b[j - 2] && a[i - 2] === b[j - 1])
                current[j] = Math.min(current[j], previousPrevious[j - 2] + 1);
        }
        [previousPrevious, previous, current] = [previous, current, previousPrevious];
    }
    return previous[b.length];
}

function tokenMatch(query, name) {
    if (query === name) return 1;
    if (query.length < 3 || name.length < 3) return 0;
    if (name.startsWith(query)) return .95;
    const longest = Math.max(query.length, name.length);
    const maxDistance = longest >= 7 ? 2 : 1;
    const distance = editDistance(query, name);
    return distance > maxDistance ? 0 : 1 - .5 * distance / longest;
}

function compare(query, name) {
    const normalizedQuery = normalizeTitle(query);
    const normalizedName = normalizeTitle(name);
    if (!normalizedQuery || !normalizedName)
        return { score: 0, coverage: 0, precision: 0, exact: false, queryTokens: 0 };
    const queryTokens = normalizedQuery.split(' ');
    const nameTokens = normalizedName.split(' ');
    const result = {
        score: 0, coverage: 0, precision: 0,
        exact: normalizedQuery === normalizedName,
        queryTokens: queryTokens.length
    };
    if (result.exact) return { ...result, score: 1, coverage: 1, precision: 1 };

    let matchedWeight = 0;
    for (const queryToken of queryTokens) {
        let best = 0;
        for (const nameToken of nameTokens) {
            const weight = tokenMatch(queryToken, nameToken);
            if (weight > best) {
                best = weight;
                if (best === 1) break;
            }
        }
        matchedWeight += best;
    }
    if (matchedWeight === 0) {
        // Trecho no meio do nome ("kart 8") ou o nome inteiro próximo, com
        // erros espalhados por mais de uma palavra.
        if (normalizedName.includes(normalizedQuery)) {
            result.score = .4;
            return result;
        }
        const longest = Math.max(normalizedQuery.length, normalizedName.length);
        if (longest > 0) {
            const similarity = 1 - editDistance(normalizedQuery, normalizedName) / longest;
            if (similarity >= .6) {
                result.score = similarity * .5;
                result.coverage = similarity * .5;
            }
        }
        return result;
    }

    result.coverage = Math.min(1, matchedWeight / queryTokens.length);
    result.precision = Math.min(1, matchedWeight / nameTokens.length);
    const sum = result.coverage + result.precision;
    result.score = sum === 0 ? 0 : 2 * result.coverage * result.precision / sum;
    if (queryTokens.length > 1 && normalizedName.startsWith(normalizedQuery + ' ')) result.score += .08;
    return result;
}

function strongMatch(query, game) {
    if (!game || nonCatalogTypes.has(game.game_type)) return false;
    const match = compare(query, game.name);
    if (match.coverage < .7) return false;
    return match.queryTokens <= 2 ? match.coverage >= .99 : match.score >= .6;
}

function searchScore(query, game) {
    return compare(query, game.name).score * 1000 + Math.log1p(Math.max(0, game.total_rating_count || 0)) * 10;
}

export function rankGames(query, rows) {
    const scored = (Array.isArray(rows) ? rows : [])
        .filter(game => game && game.id > 0 && game.name)
        .map(game => ({ game, catalog: !nonCatalogTypes.has(game.game_type) }));
    const catalog = scored.filter(item => item.catalog);
    const ranked = (catalog.length > 0 ? catalog : scored)
        .sort((left, right) => searchScore(query, right.game) - searchScore(query, left.game) ||
            (right.game.total_rating_count || 0) - (left.game.total_rating_count || 0) ||
            left.game.id - right.game.id)
        .slice(0, resultLimit);
    return ranked.map(item => item.game);
}

function alternating(indexes) {
    if (indexes.length < 2) return [...indexes];
    const result = [];
    let left = 0, right = indexes.length - 1;
    while (left <= right) {
        result.push(indexes[right--]);
        if (left <= right) result.push(indexes[left++]);
    }
    return result;
}

// O IGDB exige que todas as palavras existam no título. Se uma delas tiver
// erro de digitação, a busca pode voltar vazia ou incompleta. Removemos uma
// palavra por vez, começando pelas de conteúdo e alternando começo e fim.
export function relaxedQueries(query) {
    const tokens = String(query || '').trim().split(/\s+/).filter(Boolean);
    if (tokens.length < 2) return [];
    const content = [], stopwords = [];
    tokens.forEach((token, index) =>
        (searchStopwords.has(normalizeTitle(token)) ? stopwords : content).push(index));
    const order = [...alternating(content), ...alternating(stopwords)];
    const seen = new Set();
    const result = [];
    for (const remove of order) {
        const candidate = tokens.filter((_, index) => index !== remove).join(' ');
        if (!candidate) continue;
        const key = candidate.toLowerCase();
        if (seen.has(key)) continue;
        seen.add(key);
        result.push(candidate);
    }
    return result;
}

function images(rows) {
    return rows.map(game => ({
        id: game.id, name: game.name,
        year: game.first_release_date ? new Date(game.first_release_date * 1000).getUTCFullYear() : 0,
        platforms: (game.platforms || []).map(platform => platform.name).filter(Boolean),
        ratingCount: Math.max(0, game.total_rating_count || 0),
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

    async request(query) {
        const access = await this.token();
        const now = Date.now();
        const start = Math.max(now, this.nextRequest);
        if (start - now > 1800) {
            const error = Error('IGDB rate limit');
            error.status = 429;
            throw error;
        }
        this.nextRequest = start + Number(this.env.INTERVAL_MS || 350);
        await new Promise(resolve => setTimeout(resolve, start - now));
        const response = await fetch('https://api.igdb.com/v4/games', {
            method: 'POST', headers: { 'Client-ID': this.env.TWITCH_CLIENT_ID, Authorization: 'Bearer ' + access },
            body: fields + ' search "' + query + '"; limit ' + searchCandidateLimit + ';',
            signal: AbortSignal.timeout(8000)
        });
        if (!response.ok) {
            if (response.status === 401) {
                this.access = null;
                await this.storage.delete('oauth');
            }
            const error = Error('IGDB ' + response.status);
            error.status = response.status === 429 ? 429 : 502;
            throw error;
        }
        return await response.json();
    }

    async fetch(request) {
        const title = new URL(request.url).searchParams.get('q')?.normalize('NFC').trim();
        if (!title || title.length > 160 || /[\x00-\x1f"\\;]/.test(title))
            return new Response('Invalid title', { status: 400 });
        const normalized = title.toLowerCase();
        const digest = await crypto.subtle.digest('SHA-256', new TextEncoder().encode(normalized));
        // Fixed capacity; a collision evicts the older entry and never matches another title.
        const key = 'catalog-v4:' + (new DataView(digest).getUint16(0) % 8192);
        const cached = await this.storage.get(key);
        if (cached?.version === 4 && cached.title === normalized && cached.until > Date.now()) return Response.json(cached.data);
        if (this.pending >= 8) return new Response(null, {status:429, headers:{'Retry-After':'2'}});
        this.pending++;
        try {
            let ranked = rankGames(title, await this.request(title));
            if (!strongMatch(title, ranked[0])) {
                let best = ranked;
                for (const relaxed of relaxedQueries(title).slice(0, maxRelaxedSearches)) {
                    let more;
                    try { more = await this.request(relaxed); }
                    catch (error) {
                        // Se já há alguma suspeita, entregue-a em vez de falhar
                        // a revisão inteira por causa de uma tentativa extra.
                        if (best.length > 0) break;
                        throw error;
                    }
                    const candidates = rankGames(title, more);
                    if (candidates.length === 0) continue;
                    if (best.length === 0 || searchScore(title, candidates[0]) > searchScore(title, best[0]))
                        best = candidates;
                    if (strongMatch(title, candidates[0])) break;
                }
                ranked = best;
            }
            const data = images(ranked);
            await this.storage.put(key, { version: 4, title: normalized, until: Date.now() + (data.length ? 86400000 : 900000), data });
            return Response.json(data);
        } catch (error) {
            const status = error?.status === 429 ? 429 : 503;
            return new Response(null, { status, headers: status === 429 ? { 'Retry-After': '2' } : {} });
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
