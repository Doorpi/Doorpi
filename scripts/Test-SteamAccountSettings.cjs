const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const assert = require('node:assert/strict');
class Element {
    constructor(dataset = {}) {
        this.isConnected = true;
        this.dataset = dataset;
        this.classList = { toggle() {}, remove() {} };
        this.handlers = {};
        this.lastElementChild = {};
        this.parentElement = {};
    }
    addEventListener(name, callback) { this.handlers[name] = callback; }
    setAttribute(name, value) { this[name] = value; }
    getAttribute(name) { return this[name]; }
    removeAttribute(name) { delete this[name]; }
    click() { this.handlers.click(); }
}
const source = fs.readFileSync(path.join(__dirname, '../Doorpi/Frontend/scripts/nav-menu/210-account-settings.js'), 'utf8');
assert.doesNotMatch(source, /steamPasteKey|steamSaveManualKey|steamPasteAccount|navSteamManualKey|steamcommunity\.com\/dev/);
const start = source.indexOf('    function bindSteamAccount(');
const end = source.indexOf('    let _initialAccountSection',start);
assert.ok(start > 0 && end > start);
const requests = [];
const panel = new Element(), line = new Element();
const buttons = Object.fromEntries([...source.matchAll(/data-steam-action="(\w+)"/g)].map(([,name])=>[name,new Element({steamAction:name})]));
const nodes = new Map();
panel.querySelectorAll = () => Object.values(buttons);
panel.contains = el => Object.values(buttons).includes(el);
panel.querySelector = selector => {
    if (!nodes.has(selector)) nodes.set(selector,new Element());
    return nodes.get(selector);
};
const body = { querySelector: selector => selector === '[data-account-page=steam]' ? panel : line };
const context = vm.createContext({
    window: {_doorpiCurrentUserId:'alice'}, document:{ activeElement:null }, body, _t:key=>key,
    postToHost: request => requests.push(request), _contentItems:[], _contentIdx:0,
    _updateContentFocus() { context.document.activeElement=context._contentItems[context._contentIdx]; },
    refreshSyncUi() { context._contentItems=Object.values(buttons).filter(btn=>!btn.hidden); }
});
const steam = vm.runInContext(source.slice(start,end) + "\nbindSteamAccount(body,'alice',refreshSyncUi)",context);
const status = data => context.window._refreshSteamAccountUi({profileId:'alice', ...data});
const focus = name => { context.document.activeElement=buttons[name]; };
function check(action) {
    const message = requests.at(-1);
    assert.equal(message.action,action);
    assert.equal(message.profileId,'alice');
    assert.deepEqual(Object.keys(message).sort(),['action','profileId']);
}
steam.requestStatus(); check('steamProfileStatus');
status({profileId:'bob',linked:true,displayName:'other'});
assert.equal(buttons.steamImport.hidden,true);
status({steamId:'legacy',hasKey:true});
assert.equal(buttons.steamImport.hidden,true);
focus('steamConnect');
buttons.steamConnect.click(); check('steamConnect');
buttons.steamConnect.click();
assert.equal(requests.length,2,'Ignored repeated command before host acknowledgment');
status({phase:'authorizing',busy:true,mobileQr:''});
assert.equal(context.document.activeElement,buttons.background);
const qr=panel.querySelector('#navSteamQr');
assert.equal(qr.hidden,true);
status({phase:'authorizing',busy:true,mobileQr:'test'});
assert.equal(qr.src,'data:image/png;base64,test');
assert.equal(buttons.steamConnectPc.hidden,true);
status({profileId:'bob',phase:'authorizing',busy:true,mobileQr:'ignored'});
assert.equal(qr.src,'data:image/png;base64,test');
buttons.steamCancelConnect.click(); check('steamCancelConnect');
status({phase:'idle',busy:false});
assert.equal(qr.src,undefined);
assert.equal(context.document.activeElement,buttons.steamConnect);
focus('steamConnectPc');
buttons.steamConnectPc.click(); check('steamConnectPc');
status({phase:'authorizing',busy:true,mobileQr:null});
assert.equal(qr.hidden,true);
assert.equal(buttons.steamConnectPc.textContent,'steam.reopen');
buttons.steamConnectPc.click(); check('steamConnectPc');
status({phase:'authorizing',busy:true});
panel.hidden=true;
const outside = context.document.activeElement=new Element();
status({linked:true,busy:true,progressPercent:54});
assert.equal(context.document.activeElement,outside);
panel.hidden=false;
steam.requestStatus(); check('steamProfileStatus');
const label = '<img onerror=attack()>';
status({linked:true,busy:false,displayName:label,error:'private'});
const heading = panel.querySelector('#navSteamHeading');
assert.equal(heading.textContent,label);
assert.equal(heading.innerHTML,undefined);
buttons.steamPrivacy.click(); check('steamPrivacy');
buttons.steamImport.click(); check('steamImport');
status({linked:true,busy:true,progressPercent:72});
assert.equal(panel.querySelector('#navSteamProgress').value,72);
assert.equal(buttons.steamDisconnect.hidden,true);
assert.equal(buttons.background.hidden,false);
status({linked:true,busy:false,phase:'pending-retry',pending:true,progressPercent:100});
assert.equal(panel.querySelector('#navSteamProgress').value,99);
assert.equal(panel.querySelector('#navSteamConnectionState').textContent,'steam.partial');
status({linked:true,busy:false,phase:'complete'});
assert.equal(panel.querySelector('#navSteamProgress').parentElement.hidden,true);
assert.equal(panel.querySelector('#navSteamConnectionState').textContent,'steam.complete');
status({linked:true,busy:false});
focus('steamDisconnect');
buttons.steamDisconnect.click();
assert.equal(context.document.activeElement,buttons.cancelRemoval);
check('steamImport');
assert.equal(steam.closeRemoval(),true);
assert.equal(context.document.activeElement,buttons.steamDisconnect);
buttons.steamDisconnect.click();
buttons.confirmRemoval.click(); check('steamDisconnect');
status({linked:false});
assert.equal(buttons.steamConnect.hidden,false);
status({linked:true,personal:false,quotaPaused:true,phase:'pending-retry',pending:true,progressPercent:73});
assert.equal(buttons.steamImport.hidden,true);
assert.equal(panel.querySelector('#navSteamHint').textContent,'steam.pausedChoice');
focus('mode'); buttons.mode.click();
assert.equal(context.document.activeElement,buttons.setupKey);
buttons.setupKey.click();
assert.equal(context.document.activeElement,buttons.steamKeyPage);
buttons.steamKeyPage.click(); check('steamKeyPage');
assert.equal(context.document.activeElement,buttons.steamUseClipboard);
buttons.steamUseClipboard.click(); check('steamUseClipboard');
status({linked:true,error:'personalKey'});
assert.equal(panel.querySelector('#navSteamConnectionState').textContent,'steam.invalidKey');
assert.equal(steam.closeRemoval(),true);
assert.equal(context.document.activeElement,buttons.setupKey);
assert.equal(steam.closeRemoval(),true);
assert.equal(context.document.activeElement,buttons.mode);
status({linked:true,personal:true,savedPersonal:true});
buttons.mode.click();
assert.equal(buttons.steamModeStandard.hidden,false);
buttons.steamModeStandard.click(); check('steamModeStandard');
status({linked:true,personal:false,savedPersonal:true});
assert.equal(context.document.activeElement,buttons.mode);
buttons.mode.click();
assert.equal(context.document.activeElement,buttons.steamUseSaved);
buttons.steamUseSaved.click(); check('steamUseSaved');
panel.hidden=true;
context.document.activeElement=outside;
status({linked:true,personal:true,busy:true,phase:'achievements',progressPercent:86});
status({linked:true,personal:true,busy:false,phase:'complete'});
assert.equal(context.document.activeElement,outside);
assert.equal(panel.querySelector('#navSteamConnectionState').textContent,'steam.complete');
panel.isConnected=false;
status({linked:true,displayName:'stale'});
assert.notEqual(heading.textContent,'stale');
console.log('PASS: Steam sign-in, hybrid modes, key isolation, quota, completion after Back, privacy, explicit unlink and focus restoration.');
