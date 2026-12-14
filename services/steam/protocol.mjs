const openId = 'http://specs.openid.net/auth/2.0';
const endpoint = 'https://steamcommunity.com/openid/login';
const requiredSignature = ['op_endpoint', 'return_to', 'response_nonce', 'assoc_handle', 'claimed_id', 'identity'];
const allowedOpenId = new Set([...requiredSignature, 'ns', 'mode', 'signed', 'sig', 'invalidate_handle']);
const steamApi = 'https://api.steampowered.com/';
const encoded = new TextEncoder();

function base64url(bytes) {
    return btoa(String.fromCharCode(...bytes)).replaceAll('+', '-').replaceAll('/', '_').replaceAll('=', '');
}

export const randomId = () => base64url(crypto.getRandomValues(new Uint8Array(32)));
export const digest = async text => base64url(new Uint8Array(await crypto.subtle.digest('SHA-256', encoded.encode(text))));
export const validId = value => typeof value === 'string' && /^[A-Za-z0-9_-]{43}$/.test(value);

export function uniqueFields(params) {
    return new Set(params.keys()).size === params.size;
}

export function loginURL(callback, origin) {
    const url = new URL(endpoint);
    url.search = new URLSearchParams({
        'openid.ns': openId,
        'openid.mode': 'checkid_setup',
        'openid.return_to': callback,
        'openid.realm': origin + '/',
        'openid.identity': openId + '/identifier_select',
        'openid.claimed_id': openId + '/identifier_select',
    });
    return url.href;
}

// Only accept identity assertions from the single trusted Steam OpenID provider.
// Send every OpenID field back for direct verification, excluding our application state.
export async function verifySteam(params, callback, now) {
    const fields = new URLSearchParams();
    if (!uniqueFields(params)) return null;
    for (const [key, value] of params) {
        if (key === 'id') continue;
        if (!key.startsWith('openid.') || !allowedOpenId.has(key.slice(7)) || /[\r\n\0]/.test(value)) return null;
        fields.append(key, value);
    }
    const value = key => fields.get('openid.' + key) ?? '';
    const signed = value('signed').split(',');
    const claimed = value('claimed_id');
    const match = /^https?:\/\/steamcommunity\.com\/openid\/id\/([0-9]{17})$/.exec(claimed);
    const nonce = value('response_nonce');
    if (!match || BigInt(match[1]) < 76561197960265729n || BigInt(match[1]) > 76561202255233023n ||
        value('mode') !== 'id_res' || value('ns') !== openId || value('op_endpoint') !== endpoint ||
        value('return_to') !== callback || claimed !== value('identity') || !value('sig') ||
        signed.length !== new Set(signed).size || requiredSignature.some(k => !signed.includes(k) || !value(k)) ||
        signed.some(k => !value(k)) || !/^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}Z[\x21-\x7e]{1,235}$/.test(nonce)) return null;
    const issued = Date.parse(nonce.slice(0, 20));
    if (!Number.isFinite(issued) || Math.abs(now - issued) > 300_000) return null;

    fields.set('openid.mode', 'check_authentication');
    const response = await fetch(endpoint, {
        method: 'POST', body: fields, redirect: 'error', signal: AbortSignal.timeout(12_000),
    });
    if (!response.ok) return null;
    const lines = (await response.text()).trim().split(/\r?\n/);
    if (lines.filter(line => line.startsWith('is_valid:')).length !== 1 || !lines.includes('is_valid:true') ||
        lines.some(line => line.startsWith('ns:') && line !== 'ns:' + openId)) return null;
    return { steamId: match[1], nonce };
}

const methods = new Map([
    ['ISteamUser/GetPlayerSummaries/v2', ['steamids']],
    ['IPlayerService/GetOwnedGames/v1', ['steamid', 'include_appinfo', 'include_played_free_games',
        'include_family_licenses', 'skip_unvetted_apps', 'appids_filter[0]']],
    ['IPlayerService/GetRecentlyPlayedGames/v1', ['steamid', 'include_appinfo', 'include_played_free_games', 'appids_filter[0]']],
    ['ISteamUserStats/GetPlayerAchievements/v1', ['steamid', 'appid', 'l']],
    ['ISteamUserStats/GetSchemaForGame/v2', ['appid']],
    ['ISteamUserStats/GetGlobalAchievementPercentagesForApp/v2', ['gameid']],
]);

function appId(value) {
    return /^[1-9][0-9]{0,9}$/.test(value) && Number(value) <= 4294967295;
}

// Do not forward arbitrary paths, parameters or request headers. Always use the SteamID
// established by OpenID, and only share metadata with no user-specific parameters.
export function steamQuery(pathname, input, steamId) {
    const method = pathname.slice('/v1/steam/'.length).replace(/\/$/, '');
    const keys = methods.get(method);
    if (!keys || !uniqueFields(input) || [...input.keys()].some(k => !keys.includes(k))) return null;
    const url = new URL(method + '/', steamApi);
    const query = url.searchParams;
    const user = keys.find(k => k === 'steamid' || k === 'steamids');
    if (user) {
        if (input.get(user) !== steamId) return null;
        query.set(user, steamId);
    }
    for (const name of ['appid', 'gameid', 'appids_filter[0]']) {
        if (!keys.includes(name) || (name === 'appids_filter[0]' && !input.has(name))) continue;
        const id = input.get(name);
        if (!appId(id)) return null;
        query.set(name, id);
    }
    if (keys.includes('l')) {
        if (input.has('l') && input.get('l') !== 'portuguese') return null;
        query.set('l', 'portuguese');
    }
    for (const flag of ['include_appinfo', 'include_played_free_games', 'include_family_licenses', 'skip_unvetted_apps']) {
        if (!keys.includes(flag)) continue;
        const enabled = flag !== 'skip_unvetted_apps';
        if (input.has(flag) && ![String(enabled), enabled ? '1' : '0'].includes(input.get(flag))) return null;
        if (method.includes('GetOwnedGames')) query.set(flag, enabled ? '1' : '0');
    }
    return { url, shared: !user };
}
