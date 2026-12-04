const fs = require('node:fs');
const vm = require('node:vm');
const assert = require('node:assert/strict');
const source = fs.readFileSync(require('node:path').join(__dirname, '../Doorpi/Frontend/scripts/nav-menu/150-content-routing-and-profile.js'), 'utf8');
const start = source.indexOf('    function _profileLibraryRanking(');
const end = source.indexOf('    function _renderProfile(', start);
assert.ok(start > 0 && end > start);
const context = vm.createContext({ games: [{Name:'Black Desert',LaunchUrl:'steam://run/582660',TotalPlaytimeMinutes:7200},{Name:'Other Game',TotalPlaytimeMinutes:60}], _menuData:{history:[{Name:'Black Desert',TotalPlaytimeMinutes:1200},{Name:'Black Desert',SteamAppId:582660,TotalPlaytimeMinutes:7200},{Name:'Other Game',TotalPlaytimeMinutes:120}]} });
vm.runInContext(source.slice(start,end)+'\nglobalThis.result=[..._profileLibraryRanking(games).gameTotals.values()];',context);
assert.equal(context.result.length, 2);
assert.equal(context.result.reduce((sum, game)=>sum+game.TotalPlaytimeMinutes,0),7320);
const presentation = fs.readFileSync(require('node:path').join(__dirname,'../Doorpi/Frontend/scripts/nav-menu/145-steam-profile-presentation.js'),'utf8');
const acceptStart = presentation.indexOf('    function _acceptSteamPresentation(');
const acceptEnd = presentation.indexOf('\n    function ', acceptStart + 1);
assert.ok(acceptStart >= 0 && acceptEnd > acceptStart);
const state = { profileId: 'test', games: [{ AppId: 17 }] };
let refreshes = 0;
let syncUpdates = 0;
const viewContext = vm.createContext({
    _steamView: () => state,
    window: { isNavMenuOpen: true, _refreshSteamProfileSyncUi: () => syncUpdates++ },
    CATS: [{ id: 'profile' }], _catIdx: 0, _profileSubView: 'gaming',
    _renderContent: () => assert.fail('Steam status redraws achievement detail'),
    document: {
        querySelector: selector => selector === '.nav-achievements-profile' ? { refreshTrophies: () => refreshes++ } : null,
        querySelectorAll: () => []
    }
});
const accept = vm.runInContext(presentation.slice(acceptStart, acceptEnd) + '\n_acceptSteamPresentation;', viewContext);
const status = { type: 'steamProfileStatus', profileId: 'test' };
const originalGames = state.games;
accept({ ...status, busy: true, progressPercent: 42 });
assert.equal(state.progressPercent, 42);
assert.equal(syncUpdates, 1);
assert.equal(refreshes, 0);
assert.equal(state.games, originalGames);
const updatedGames = [{ AppId: 17, unlocked: 2 }];
accept({ ...status, achievementIndex: updatedGames });
assert.equal(refreshes, 1);
assert.equal(state.games, updatedGames);
console.log('PASS: reconcile maximum per game before summing totals; progress does not redraw achievement details.');
