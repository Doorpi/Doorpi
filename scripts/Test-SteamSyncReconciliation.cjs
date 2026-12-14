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
const rank = vm.runInContext('_profileLibraryRanking',context);
const local = {Id:'original',Name:'Nome editável',TotalPlaytimeMinutes:492};
context._menuData.history = [{...local,Name:'Nome anterior'}];
assert.equal(rank([local]).gameTotals.size,1,'Identical local keys may have different names');
context._menuData.history = Array.from({length:25}, (_,i)=>({
    Id:'row-'+i, LibraryGameKey:local.Id, Name:'Supermarket Simulator', SteamAppId:2670630, TotalPlaytimeMinutes:492
}));
for(let i=0;i<3;i++){
    const {gameTotals} = rank([local,{...local,Id:'duplicate',LocalSteamAppId:2670630}]);
    assert.equal(gameTotals.size,1);
    assert.equal(gameTotals.get('steam:2670630').TotalPlaytimeMinutes,492);
}
const unrelated = {Id:'other',Name:'Supermarket Simulator',IgdbId:17,TotalPlaytimeMinutes:9999};
let totals = rank([local,unrelated]).gameTotals;
assert.equal(totals.get('steam:2670630').TotalPlaytimeMinutes,492);
assert.equal(totals.get('igdb:17').TotalPlaytimeMinutes,9999);
totals = rank([{...local,LocalSteamAppId:234,TotalPlaytimeMinutes:2}]).gameTotals;
assert.equal(totals.get('steam:2670630').TotalPlaytimeMinutes,492);
assert.equal(totals.get('steam:234').TotalPlaytimeMinutes,2);
const evidence = {Id:'history',LibraryGameKey:local.Id,StatisticsKey:'first',Name:'Original',SteamAppId:2670630,IgdbId:274920,TotalPlaytimeMinutes:492};
context._menuData.history = [evidence];
totals = rank([{...local,StatisticsKey:'second',TotalPlaytimeMinutes:4}]).gameTotals;
assert.equal(totals.get('steam:2670630').TotalPlaytimeMinutes,492);
assert.equal(totals.get('local:second').TotalPlaytimeMinutes,4,'Replacing the executable does not transfer the previous session');
const alias = {...local,Id:'alias',IgdbId:274920,TotalPlaytimeMinutes:515};
totals = rank([alias]).gameTotals;
assert.equal(totals.size,1);
assert.equal(totals.get('steam:2670630').TotalPlaytimeMinutes,515,'A confirmed ID pair uses the larger local time');
context._menuData.history.push({...evidence,Id:'edition',StatisticsKey:'other',SteamAppId:234});
totals = rank([alias]).gameTotals;
assert.equal(totals.size,3,'Ambiguous editions cannot transfer playtime through a shared IGDB match');
context._menuData.history = [{Name:'Original',SteamAppId:2670630,TotalPlaytimeMinutes:492},{Name:'Original',TotalPlaytimeMinutes:9999}];
totals = rank([]).gameTotals;
assert.equal(totals.get('steam:2670630').TotalPlaytimeMinutes,492,'A bare title cannot increase Steam time');
context._menuData.history = [];
totals = rank([{...local,LaunchCommand:'steam://rungameid/2670630',LaunchUrl:'steam://run/17'},
    {...local,Id:'rom',EmulatorId:'virtual',RomPath:'game.bin',LocalSteamAppId:2670630}]).gameTotals;
assert.equal(totals.size,2);
assert.equal(totals.get('steam:2670630').Id,local.Id);
assert.equal(totals.get('local:rom').Id,'rom');
const presentation = fs.readFileSync(require('node:path').join(__dirname,'../Doorpi/Frontend/scripts/nav-menu/145-steam-profile-presentation.js'),'utf8');
const rows = vm.runInNewContext(presentation.slice(presentation.indexOf('    function _profileGameRows('),
    presentation.indexOf('    function _gameProgress(')) + '\n_profileGameRows');
const items = rows(new Map([['igdb:17',unrelated]]),{
    games:[{AppId:17,Name:unrelated.Name,PlaytimeMinutes:100},{AppId:17,Name:unrelated.Name,PlaytimeMinutes:30}],
    retroIndex:[{id:17,igdbId:17,name:unrelated.Name,art:'https://data.local/images/grid/17.jpg',unlocked:2}]
});
assert.equal(items.length,3);
assert.equal(items.find(row=>row.key==='steam:17').minutes,100);
assert.equal(items.find(row=>row.key==='igdb:17').minutes,9999);
assert.equal(items.find(row=>row.key==='retro:17').art,'https://data.local/images/grid/17.jpg');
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
