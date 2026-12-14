const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');

const read = file => fs.readFileSync(path.join(__dirname, '..', file), 'utf8');
const link = read('Doorpi/Steam/SteamLinkClient.cs');
const steam = read('Doorpi/Steam/SteamWebApiClient.cs');
const host = read('Doorpi/MainWindow.SteamConnect.cs');
const web = read('Doorpi/MainWindow.WebApps.cs');
const project = read('Doorpi/Doorpi.csproj');
const settings = read('Doorpi/Frontend/scripts/nav-menu/210-account-settings.js');
const worker = read('services/steam/worker.mjs');
const origin = read('services/steam/wrangler.toml').match(/^ORIGIN = "([^"]+)"$/m)[1];

assert.ok(link.includes('Origin = "' + origin + '"'));
for (const route of ['/v1/link/start','/v1/link/open','/v1/link/poll','/v1/disconnect']) {
    assert.ok(link.includes(route) && worker.includes(route),route);
}
for (const action of ['steamConnect', 'steamCancelConnect', 'steamDisconnect', 'steamImport', 'steamPrivacy']) {
    assert.ok(settings.includes('data-steam-action="' + action + '"'),action);
}
assert.doesNotMatch(host + project + web, /SteamConnectionCapture|AttachSteamConnectAsync|web-scripts[\\/]steam-connect\b/);
assert.doesNotMatch(host + settings + link + steam, /steamcommunity\.com\/dev\/apikey|x-webapi-key|api\.steampowered\.com|steamSaveManualKey|steamPasteKey/i);
assert.match(link, /SHA256\.HashData/);
assert.match(link, /RandomNumberGenerator\.GetBytes\(32\)/);
assert.match(steam, /Headers\.Authorization\s*=\s*new\("Bearer"/);
assert.match(host, /else OpenSteamBrowser\(attempt\.Url\.AbsoluteUri\)/);
assert.match(host, /PngByteQRCodeHelper\.GetQRCode\(attempt\.Url\.AbsoluteUri,/);
assert.match(host, /_steamMobileQr = null/);
assert.ok(settings.includes('data-steam-action="steamConnectPc"'));
assert.match(host, /IsCurrentSession\(owner,\s*generation\)/);
assert.match(host, /SteamProfileStore\.SaveSession/);
assert.match(host, /_steamAuthorization\?\.Cancel\(\)/);
console.log('PASS Steam browser link, pinned Worker origin and native session isolation.');
