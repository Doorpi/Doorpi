// Full shipped document/bundles, isolated browser and fake native transport.
// No installed Doorpi state or user browser profile is read.
const fs=require('node:fs'),path=require('node:path'),http=require('node:http'),assert=require('node:assert/strict');
const {spawn}=require('node:child_process');
const root=path.resolve(__dirname,'..'),web=path.join(root,'Doorpi/wwwroot'),output=path.join(root,'artifacts/full-startup');
fs.mkdirSync(output,{recursive:true});
const sleep=ms=>new Promise(r=>setTimeout(r,ms));
async function until(fn,label){for(let i=0;i<200;i++){if(await fn())return;await sleep(100);}throw Error('Timed out: '+label);}
async function connect(url){
 const socket=new WebSocket(url),pending=new Map();let next=0;
 socket.addEventListener('message',event=>{const data=JSON.parse(event.data),request=pending.get(data.id);if(!request)return;pending.delete(data.id);clearTimeout(request.timer);data.error?request.reject(Error(JSON.stringify(data.error))):request.resolve(data.result);});
 await new Promise((resolve,reject)=>{socket.addEventListener('open',resolve,{once:true});socket.addEventListener('error',reject,{once:true});});
 return {send(method,params={}){return new Promise((resolve,reject)=>{const id=++next,timer=setTimeout(()=>reject(Error('CDP timeout: '+method)),15000);pending.set(id,{resolve,reject,timer});socket.send(JSON.stringify({id,method,params}));});},close:()=>socket.close()};
}
(async()=>{
 let chrome,client,finishSlowResource;
 const server=http.createServer((req,res)=>{
  let pathname=decodeURIComponent(new URL(req.url,'http://localhost').pathname);
  if(pathname==='/delayed-image'){
   finishSlowResource=()=>res.writeHead(204).end();
   return;
  }
  const fixture=pathname==='/test-videos/'+'a'.repeat(32)+'.mp4';
  const file=fixture?path.join(__dirname,'fixtures/intro-video.mp4'):path.resolve(web,'.'+pathname);
  if((!fixture&&!file.startsWith(web+path.sep))||!fs.existsSync(file)||!fs.statSync(file).isFile()){res.writeHead(404).end();return;}
  const mime={'.html':'text/html','.js':'text/javascript','.css':'text/css','.json':'application/json','.wav':'audio/wav','.m4a':'audio/mp4','.mp4':'video/mp4','.webm':'video/webm','.woff2':'font/woff2'}[path.extname(file)]||'application/octet-stream';
  let bytes=fs.readFileSync(file);
  if(pathname==='/intros/custom-video.html') bytes=Buffer.from(bytes.toString().replace('https://data.local/intros/videos/','/test-videos/'));
  const headers={'Content-Type':mime,'Cache-Control':'no-store','Content-Length':bytes.length};
  const range=/^bytes=(\d+)-(\d*)$/.exec(req.headers.range||'');
  if(range && /^(audio|video)\//.test(mime)){
   const start=Number(range[1]),end=range[2]?Math.min(Number(range[2]),bytes.length-1):bytes.length-1;
   if(start>end){res.writeHead(416).end();return;}
   res.writeHead(206,{...headers,'Accept-Ranges':'bytes','Content-Range':`bytes ${start}-${end}/${bytes.length}`,'Content-Length':end-start+1});
   res.end(bytes.subarray(start,end+1));return;
  }
  res.writeHead(200,headers);res.end(bytes);
 });
 try{
  await new Promise(r=>server.listen(0,'127.0.0.1',r));const base='http://127.0.0.1:'+server.address().port;
  const profile=path.join(output,'browser-'+Date.now());
  chrome=spawn(process.env.DOORPI_PREVIEW_CHROME||'C:\\Program Files\\Google\\Chrome\\Application\\chrome.exe',['--headless=new','--no-first-run','--disable-background-networking','--disable-extensions','--mute-audio','--autoplay-policy=no-user-gesture-required','--remote-debugging-port=0','--remote-debugging-address=127.0.0.1','--user-data-dir='+profile,'about:blank'],{windowsHide:true,stdio:'ignore'});
  const portFile=path.join(profile,'DevToolsActivePort');await until(()=>fs.existsSync(portFile),'browser');
  const port=fs.readFileSync(portFile,'utf8').split(/\r?\n/)[0],targets=await(await fetch('http://127.0.0.1:'+port+'/json/list')).json();
  client=await connect(targets.find(t=>t.type==='page').webSocketDebuggerUrl);
  const evaluate=async expression=>{const r=await client.send('Runtime.evaluate',{expression,awaitPromise:true,returnByValue:true});if(r.exceptionDetails)throw Error(JSON.stringify(r.exceptionDetails));return r.result.value;};
  await client.send('Page.enable');

  await client.send('Page.addScriptToEvaluateOnNewDocument',{source:`
   if(window===top){
    const mode=new URLSearchParams(location.search).get('mode');
    if(mode==='slow-resource')document.addEventListener('DOMContentLoaded',()=>{
     const image=document.createElement('img');image.hidden=true;image.src='/delayed-image';document.body.appendChild(image);
    });
    window.__doorpiBootstrapManaged=!!mode;
    if(mode==='none') window.__doorpiIntroChoice={id:'none'};
    if(mode==='extended') window.__doorpiIntroChoice={id:'doorpi-neon'};
    if(mode==='custom'||mode==='missing') window.__doorpiIntroChoice={id:'custom',file:(mode==='missing'?'b':'a').repeat(32)+'.mp4'};
    addEventListener('doorpi:intro-complete',e=>window.testFinish=e.detail.reason);
    addEventListener('message',event=>{
     if(event.data?.type!=='doorpi:intro:handoff' || event.source!==document.getElementById('doorpiIntroFrame')?.contentWindow)return;
     requestAnimationFrame(()=>{
      const curtain=document.getElementById('doorpiBootCurtain');
      const sequence=document.getElementById('doorpiIntroFrame')?.contentDocument?.getElementById('boot-sequence');
      window.testHandoff={fading:curtain?.style.opacity==='0', visibleLogo:sequence&&sequence.ownerDocument.defaultView.getComputedStyle(sequence).visibility==='visible'};
     });
    });
    window.testErrors=[];window.testMessages=[];const listeners=[];
    addEventListener('error',e=>testErrors.push(e.message));addEventListener('unhandledrejection',e=>testErrors.push(String(e.reason)));
    window.testHost=data=>listeners.forEach(fn=>fn({data:JSON.stringify(data)}));
    window.chrome=window.chrome||{};chrome.webview={addEventListener:(name,fn)=>listeners.push(fn),postMessage:text=>{
     const m=typeof text==='string'?JSON.parse(text):text;testMessages.push(m);
     if(m.action==='requestThemeSettings')setTimeout(()=>testHost({type:'themeSettingsState',requestId:m.requestId,profileId:m.profileId,ok:true,revision:'1',profileRevision:'1',generation:'1',deviceRevision:'1',deviceTheme:'default',themes:[],parts:{}}),20);
    }};
    const originalFetch=fetch;window.fetch=(url,...args)=>{
     const address=String(url);if(address.startsWith('https://app.local/'))return originalFetch(address.replace('https://app.local',location.origin),...args);
     if(address==='https://data.local/media.json' && window.testMedia)return Promise.resolve(Response.json(window.testMedia));
     if(address.startsWith('https://data.local/'))return Promise.resolve(new Response('[]',{headers:{'Content-Type':'application/json'}}));
     return originalFetch(url,...args);
    };
    window.__doorpiConsoleShellExplorerReady=true;
   }
  `});
  await client.send('Page.navigate',{url:base+'/index.html?mode=slow-resource'});
  await until(()=>finishSlowResource && evaluate("window.testMessages?.some(m=>m.action==='doorpiFrontendReady')"),'handlers ready before load');
  await evaluate("testHost({type:'usersList',users:[{Id:'test',Name:'Teste'}],currentUserId:'',sessionActive:false,requireSelection:true})");
  await until(()=>evaluate("testMessages.some(m=>m.action==='doorpiHomeInteractiveReady')"),'early profile picker');
  assert.equal(await evaluate("document.readyState"),'interactive','The picker is prepared while navigation is still pending');
  assert.equal(await evaluate("document.querySelectorAll('#doorpiUserPicker').length"),1);
  finishSlowResource();
  await until(()=>evaluate("document.readyState==='complete'"),'delayed resource released');
  assert.deepEqual(await evaluate('testErrors'),[]);
  console.log('PASS profiles accepted before load with a delayed subresource');
  await client.send('Page.navigate',{url:base+'/index.html'});
  await until(()=>evaluate("location.search===''&&document.readyState==='complete'&&typeof showUserPicker==='function'"),'full document');
  console.log('Document ready',await evaluate('testErrors'));
  await until(()=>evaluate('DoorpiIntro.isComplete()'),'real intro completion without profiles');
  console.log('Intro complete',await evaluate('testErrors'));
  await evaluate("testHost({type:'usersList',users:[{Id:'test',Name:'Teste'}],currentUserId:'test',sessionActive:false,requireSelection:true})");
  await until(()=>evaluate("document.body.classList.contains('user-picker-open')&&document.activeElement?.classList.contains('doorpi-user-card')"),'late profile picker');
  const result=await evaluate("({errors:testErrors,active:document.activeElement.className,picker:getComputedStyle(document.getElementById('doorpiUserPicker')).display,messages:testMessages.map(m=>m.action)})");
  fs.writeFileSync(path.join(output,'result.json'),JSON.stringify(result,null,2));
  assert.deepEqual(result.errors,[]);console.log('PASS full-document startup and profiles arriving after intro');
  assert.equal(await evaluate('testFinish'),'message','Short intro completes on its cue');
  for(const mode of ['short','extended','custom','none','missing']){
   await client.send('Page.navigate',{url:base+'/index.html?mode='+mode});
   await until(()=>evaluate(`location.search==='?mode=${mode}' && document.readyState==='complete' && window.DoorpiIntro?.isPrepared()`),mode+' prepared');
   const users=[{Id:'test',Name:'Teste'}];
   await evaluate(`testHost({type:'usersList',users:${JSON.stringify(users)},currentUserId:'test',sessionActive:false,requireSelection:true})`);
   await until(()=>evaluate("!!document.getElementById('doorpiUserPicker')"),mode+' early picker');
   const cover=await evaluate("document.elementFromPoint(innerWidth/2,innerHeight/2)?.closest('#doorpiBootCurtain')?.id");
   assert.equal(cover,'doorpiBootCurtain','Early picker must remain behind the opaque cover');
   const plays=['short','extended','custom'].includes(mode);
   if(mode==='none') assert.equal(await evaluate("document.getElementById('doorpiIntroFrame')===null"),true,'Never play must not instantiate a player');
   if(mode==='custom'){
    const media=await evaluate(`(()=>{const m=doorpiIntroFrame.contentDocument.querySelector('video');return {ready:m.readyState,paused:m.paused,time:m.currentTime,error:m.error?.message}})()`);
    assert.ok(media.ready>=2 && media.paused && media.time===0,mode+' preloaded: '+JSON.stringify(media));
   }
   await evaluate("window.__doorpiPresentationReleased=true;dispatchEvent(new Event('doorpi:boot-presentation-released'))");
   if(mode==='extended') {
    await until(()=>evaluate("doorpiIntroFrame?.contentDocument?.body?.classList.contains('boot-step-draw')"),'classic Neon motion');
    assert.equal(await evaluate("doorpiIntroFrame.contentWindow.eval('introAudio.currentTime') > 0"),true,'Neon original soundtrack playing');
   }
   if(mode==='short') await until(()=>evaluate('doorpiIntroFrame.contentDocument.getAnimations().length===4'),'signature motion');
   if(mode==='custom'){
    await until(()=>evaluate("doorpiIntroFrame.contentDocument.querySelector('video').currentTime>0.1"),mode+' playing');
    assert.equal(await evaluate("document.elementFromPoint(innerWidth/2,innerHeight/2)?.id"),'doorpiIntroFrame');
   }
   await until(()=>evaluate('DoorpiIntro.isComplete()'),mode+' complete');
   if(mode==='extended') {
    assert.deepEqual(await evaluate('testHandoff'),{fading:true,visibleLogo:true},'The same Neon cue starts the profile dissolve while the logo is still visible');
    assert.equal(await evaluate("doorpiIntroFrame.contentWindow.eval('introAudio.paused')"),false,'The soundtrack tail continues underneath the profiles');
   }
   if(mode==='none') assert.equal(await evaluate("!document.getElementById('doorpiBootCurtain') && document.body.classList.contains('user-picker-open')"),true,'Native release must lead directly to the picker');
   assert.equal(await evaluate('testFinish'),plays?'message':mode==='none'?'disabled-or-session-recovery':'media-unavailable');

   assert.deepEqual(await evaluate('testErrors'),[]);
   console.log('PASS managed startup with '+mode+' and a precomposed picker');
  }

  await client.send('Page.navigate',{url:base+'/index.html'});
  await until(()=>evaluate("location.search==='' && document.readyState==='complete' && window.DoorpiIntro?.isComplete()"),'personalization document');
  await client.send('Emulation.setFocusEmulationEnabled',{enabled:true});
  await evaluate(`testHost({type:'windowLostFocus'});
   testHost({type:'runtimeSessionsChanged',running:[{channel:'media',kind:'web',name:'Browser',url:'https://example.test'}],shouldMuteDoorpiAudio:true});
   testHost({type:'mediaAppClosed'});
   testHost({type:'gameLaunchDone',shouldMuteDoorpiAudio:false});
   testHost({type:'windowFocused',focusCarousel:true,appAlive:false,shouldMuteDoorpiAudio:false});
   testHost({type:'runtimeSessionsChanged',running:[],shouldMuteDoorpiAudio:false});`);
  await sleep(250);
  assert.deepEqual(await evaluate("[window.isDoorpiFocused,window.isMediaAppActive,window._isExternalAppRunning,DoorpiRuntimeState.running.length,testErrors]"),[true,false,false,0,[]]);
  console.log('PASS simulated browser return clears the external session and restores Home state');
  await evaluate(`testHost({type:'catalogOpen',review:'import',games:[{name:'Resident Evil 2',minutes:0}]});
    testHost({type:'catalogMatches',review:'import',request:testMessages.at(-1).request,index:0,matches:[
      {id:11,name:'Resident Evil 2',year:1998,platforms:['PlayStation']},
      {id:12,name:'Resident Evil 2',year:2019,platforms:['PC (Microsoft Windows)']}]})`);
  assert.deepEqual(await evaluate("[...document.querySelectorAll('.doorpi-social-match small')].map(el=>el.textContent)"),
    ['1998 · PlayStation · IGDB 11','2019 · PC (Microsoft Windows) · IGDB 12']);
  fs.writeFileSync(path.join(output,'import-review.png'), Buffer.from((await client.send('Page.captureScreenshot',{format:'png'})).data,'base64'));
  await evaluate("DoorpiSocialUi.back()");
  assert.deepEqual(await evaluate("[testMessages.at(-1).action,DoorpiSocialUi.isOpen()]"),['catalogClose',false]);
  console.log('PASS unplayed game review outside account settings displays IDs and cancels without saving');
  await evaluate(`testHost({type:'catalogOpen',review:'numbered',games:[{name:'Guitar Hero III',minutes:30},{name:'YARC Launcher'}]});
    window.reviewArrow = key => document.activeElement.dispatchEvent(new KeyboardEvent('keydown',{key:'Arrow'+key,bubbles:true,cancelable:true}));
    reviewArrow('Right');reviewArrow('Right');`);
  assert.ok(await evaluate("document.activeElement.matches('.doorpi-social-review form button')"));
  await evaluate(`reviewArrow('Left');reviewArrow('Left');reviewArrow('Down');reviewArrow('Right')`);
  assert.deepEqual(await evaluate("[testMessages.at(-1).index,document.activeElement.value]"),[1,'YARC Launcher']);
  await evaluate("reviewArrow('Down');DoorpiSocialUi.activate();DoorpiSocialUi.back()");
  assert.deepEqual(await evaluate("[document.activeElement.textContent,testMessages.at(-1).action]"),['Jogo indisponível','catalogSearch']);
  await evaluate("DoorpiSocialUi.activate();DoorpiSocialUi.activate()");
  assert.deepEqual(await evaluate("[testMessages.at(-1).action,testMessages.at(-1).index]"),['catalogUnavailable',1]);
  await evaluate(`testHost({type:'catalogSaved',review:'numbered',index:1,error:''});
    testHost({type:'catalogMatches',review:'numbered',request:testMessages.at(-1).request,index:0,matches:[
        {id:2671,name:'Guitar Hero III: Legends of Rock',year:2007,platforms:['PC (Microsoft Windows)']}]});
    reviewArrow('Right');DoorpiSocialUi.activate();DoorpiSocialUi.back();`);
  assert.ok(await evaluate("document.activeElement.matches('.doorpi-social-match') && !document.querySelector('[data-confirm-match]')"));
  await evaluate("reviewArrow('Left');DoorpiSocialUi.back();delete window.reviewArrow");
  assert.equal(await evaluate("DoorpiSocialUi.isOpen()"),false);
  console.log('PASS IGDB two-column controls, dismissal confirmation, cancellation and focus recovery');
  const quickPanelFrameMs = await evaluate(`(async () => {
   window.isDoorpiStableHomeState = () => true;
   window.quickStart = testMessages.length;
   const start = performance.now();
   DoorpiQuickPanel.openMenu();
   await new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(resolve)));
   return Math.round(performance.now() - start);
  })()`);
  console.log('Quick Panel first open through two animation frames: ' + quickPanelFrameMs + ' ms (browser fixture)');
  await until(()=>evaluate("document.activeElement?.matches('#doorpiQuickPanel [data-section=sound]')"),'quick panel opens on Sound');
  assert.deepEqual(await evaluate("testMessages.slice(quickStart).filter(m=>['requestSoundStatus','requestUpdateStatus','requestWindowsUpdateStatus','requestGpuUpdateStatus'].includes(m.action))"),[],'Opening the Quick Panel sidebar only uses cached status');
  assert.deepEqual(await evaluate(`(()=>{
   const sidebar=document.querySelector('#doorpiQuickPanel .dq-sidebar');
   return {actions:[...sidebar.querySelectorAll('.dq-menu-btn')].map(button=>button.dataset.section),
    icons:sidebar.querySelectorAll('.dq-menu-btn svg').length,
    hint:[...sidebar.querySelectorAll('.dq-menu-open')].filter(el=>getComputedStyle(el).visibility==='visible').length};
  })()`),{actions:['sound','connectivity','controls','storage','updates','settings','screenshots','files','personalization','power'],icons:0,hint:1});
  assert.deepEqual(await evaluate(`(()=>{
   const previousGlyph=document.activeElement.querySelector('.dq-menu-open .gp-face-btn');
   DoorpiQuickPanel.handleDirection('DOWN');
   const nextGlyph=document.activeElement.querySelector('.dq-menu-open .gp-face-btn');
   return [getComputedStyle(previousGlyph).visibility,getComputedStyle(nextGlyph).visibility];
  })()`),['hidden','visible'],'Only the newly focused row paints the A glyph during a move');
  await evaluate("DoorpiQuickPanel.handleDirection('RIGHT')");
  await until(()=>evaluate("document.activeElement?.matches('#doorpiQuickPanel [data-connectivity-view]')"),'Right enters the highlighted quick panel section');
  await evaluate('DoorpiQuickPanel.back()');
  await until(()=>evaluate("document.activeElement?.matches('#doorpiQuickPanel [data-section=connectivity]')"),'Back restores quick panel section focus');
  await evaluate("for(let i=0;i<7;i++) DoorpiQuickPanel.handleDirection('DOWN')");
  await until(()=>evaluate("document.activeElement?.matches('#doorpiQuickPanel [data-section=personalization]')"),'quick panel personalization focus');
  assert.ok(await evaluate(`(()=>{
   const choice=document.activeElement;
   DoorpiQuickPanel.setDoorpiUpdateStatus({doorpiUpdateAvailable:true});
   DoorpiQuickPanel.setWindowsUpdateStatus({updates:[]});
   DoorpiQuickPanel.setGpuUpdateStatus({adapters:[]});
   return choice.isConnected && document.activeElement===choice && !document.querySelector('#doorpiQuickPanel .dq-dot').hidden;
  })()`),'Background statuses update the badge without rebuilding the quick panel');
  await evaluate("DoorpiQuickPanel.handleDirection('RIGHT')");
  await until(()=>evaluate("window._navMenuPhase==='open' && !!document.getElementById('personalizationPanel')"),'personalization opened');
  await until(()=>evaluate("document.querySelector('#personalizationStage iframe[src*=doorpi-neon]')?.dataset.prepared==='true'"),'extended preview warmed before focus');
  assert.ok(await evaluate(`(()=>{
   window.testPersonalizationPanel=document.getElementById('personalizationPanel');
   window.testPreparedFrame=testPersonalizationPanel.querySelector('iframe[src*="doorpi-neon"]');
   _navMenuHandleKey('ArrowDown');
   window.testIntroChoice=document.activeElement;
   return testIntroChoice.id==='intro-choice-doorpi-neon' &&
    testPreparedFrame.classList.contains('is-ready') && testPreparedFrame.isConnected;
  })()`),'Controller focus shows the already prepared preview in the same turn');
  await evaluate(`testHost({type:'introSettingsState',requestId:testMessages.find(m=>m.action==='requestIntroSettings').requestId,selection:{id:'assinatura',revision:'1'}});
   _navMenuCurrentUserChanged({Id:'test',Name:'Teste'},'test',true);`);
  await until(()=>evaluate("document.querySelector('#intro-choice-assinatura').getAttribute('aria-pressed')==='true'"),'intro settings reply');
  await until(()=>evaluate("!!document.querySelector('#personalizationStage iframe.is-ready[src*=doorpi-neon]')"),'extended preview ready');
  await until(()=>evaluate("testPreparedFrame.contentDocument?.body.classList.contains('boot-step-draw')"),'extended preview draws');
  assert.ok(await evaluate('testPersonalizationPanel.isConnected && document.activeElement===testIntroChoice'),'The initial reads preserve personalization DOM and focus');
  assert.ok(await evaluate(`(()=>{
   const frame=document.querySelector('#personalizationStage iframe.is-ready');
   return frame.contentDocument.body.classList.contains('boot-step-draw') &&
    frame.contentDocument.querySelectorAll('#door-glass stop').length===4 && frame.contentWindow.eval('introAudio.paused');
  })()`),'The classic preview draws immediately with the updated palette and no audio');
  await until(()=>evaluate("personalizationStage.dataset.scene==='arrival'"),'extended preview reaches profiles');
  const profilePreview=await evaluate(`(()=>{
   const handled=_navMenuHandleKey('ArrowDown');
   const stage=document.getElementById('personalizationStage');
   const frame=stage.getBoundingClientRect();
   const profiles=stage.querySelector('.personalization-demo-profiles').getBoundingClientRect();
   return {scene:stage.dataset.scene, focus:document.activeElement.id, handled,
    target:stage.dataset.preview, marked:document.querySelector('.personalization-choice.nav-focused-el')?.id,
    offset:(frame.x+frame.width/2)-(profiles.x+profiles.width/2)};
  })()`);
  assert.equal(profilePreview.scene,'profiles',JSON.stringify(profilePreview));
  assert.ok(Math.abs(profilePreview.offset)<1,JSON.stringify(profilePreview));
  await evaluate("_navMenuHandleKey('ArrowUp')");
  assert.equal(await evaluate("document.querySelector('#personalizationStage iframe.is-ready')===testPreparedFrame"),true,'Returning reuses the same player');
  await until(()=>evaluate("testPreparedFrame.contentDocument?.body.classList.contains('boot-step-draw') && !testPreparedFrame.contentDocument.body.classList.contains('boot-step-detonate')"),'preview restarts on reuse');
  await client.send('Emulation.setDeviceMetricsOverride',{width:1280,height:720,deviceScaleFactor:1,mobile:false});
  const nextPersonalizationAction=()=>evaluate("(_navMenuHandleKey('ArrowDown'),document.activeElement.id)");
  for (const id of ['intro-choice-none','intro-choice-custom','personalizationSound','personalizationThemes']) {
   assert.equal(await nextPersonalizationAction(),id,'Down follows the visible personalization rows');
   assert.ok(await evaluate(`(()=>{
    const action=document.activeElement, row=action.getBoundingClientRect();
    const nav=action.closest('.personalization-nav')?.getBoundingClientRect();
    return !!nav && row.height>0 && row.top>=nav.top && row.bottom<=nav.bottom;
   })()`),'Focused personalization row is visible at 720p: '+id);
  }
  assert.equal(await evaluate("document.getElementById('personalizationSoundActions').hidden && document.getElementById('personalizationVideoActions').hidden"),true,'Focus never expands the file actions');
  await evaluate("_navMenuHandleKey('ArrowUp');_navMenuHandleKey('Enter')");
  assert.equal(await nextPersonalizationAction(),'achievementSoundImport','Confirm expands the sound actions');
  await evaluate("_navMenuHandleKey('Enter')");
  assert.equal(await evaluate('testMessages.at(-1).action'),'importAchievementSound','Confirm dispatches the audio picker');
  await evaluate("testHost({type:'introSettingsState',requestId:testMessages.at(-1).requestId,selection:{id:'assinatura',revision:'2',soundName:'Demo.wav'}})");
  assert.equal(await nextPersonalizationAction(),'achievementSoundPreview');
  assert.equal(await nextPersonalizationAction(),'achievementSoundReset');
  await evaluate("for(let i=0;i<4;i++) _navMenuHandleKey('ArrowUp')");
  assert.equal(await evaluate('document.activeElement.id'),'intro-choice-custom');
  await evaluate("_navMenuHandleKey('Enter')");
  assert.equal(await nextPersonalizationAction(),'introImport');
  assert.equal(await evaluate("document.getElementById('personalizationSoundActions').hidden && getComputedStyle(document.activeElement).transform==='none'"),true,'Only the expanded group stays open and the action does not scale');
  await evaluate("_navMenuHandleKey('Enter')");
  assert.equal(await evaluate('testMessages.at(-1).action'),'importIntroVideo','Confirm dispatches the video picker');
  await evaluate("testHost({type:'introSettingsState',requestId:testMessages.at(-1).requestId,selection:{id:'custom',revision:'3',hasVideo:true,file:'a'.repeat(32)+'.mp4',name:'Demo.mp4',soundName:'Demo.wav'}})");
  assert.deepEqual(await evaluate("[document.activeElement.id,document.getElementById('introImportLabel').textContent,document.getElementById('introFileName').textContent]"),['introImport','Trocar vídeo…','Demo.mp4']);
  assert.deepEqual(await evaluate('testErrors'),[]);
  console.log('PASS instant previews, centered profiles, and stable focus during first async updates');
  await evaluate("closeNavMenu()");
  await until(()=>evaluate("window._navMenuPhase==='closed'"),'settings closes');
  await evaluate('openNavMenu(2)');
  await until(()=>evaluate("window._navMenuPhase==='open' && !!document.querySelector('.nav-settings-home-nav')"),'settings directory');
  const measureSettings = async (width,height,deviceScaleFactor=1) => {
   await client.send('Emulation.setDeviceMetricsOverride',{width,height,deviceScaleFactor,mobile:false});
   return evaluate(`(async()=>{
    await new Promise(resolve=>requestAnimationFrame(()=>requestAnimationFrame(resolve)));
    const list=document.querySelector('.nav-settings-home-nav');
    // Wait for the responsive padding transition before comparing settled viewports.
    await Promise.allSettled(list.closest('.nav-content').getAnimations().filter(a=>a instanceof CSSTransition).map(a=>a.finished));
    const tabs=document.querySelector('.nav-cat-list');
    const font=selector=>Math.round(parseFloat(getComputedStyle(document.querySelector(selector)).fontSize)*10)/10;
    const title=document.querySelector('.nav-content-title').getBoundingClientRect();
    const bounds=list.getBoundingClientRect();
    return {row:font('.nav-settings-home-item'),tab:font('.nav-cat-label'),
     fits:list.scrollHeight<=list.clientHeight+1 && tabs.scrollWidth<=innerWidth,
     aligned:title.left<=innerWidth*.11 && title.top<=innerHeight*.16 && bounds.height>=innerHeight*.74,
     width:Math.round(bounds.width)};
   })()`);
  };
  const qhd=await measureSettings(2560,1440);
  assert.ok(qhd.fits && qhd.aligned && qhd.row>=28 && qhd.row<=31 && qhd.tab<=25,JSON.stringify(qhd));
  assert.deepEqual(await measureSettings(3440,1440),qhd,'Extra horizontal space does not enlarge the settings directory');
  const hd=await measureSettings(1280,720);
  assert.ok(hd.fits && hd.row>=17,JSON.stringify(hd));
  assert.deepEqual(await measureSettings(1280,720,1.5),hd,'Equivalent logical viewports retain identical settings geometry');
  const tv=await measureSettings(3840,2160);
  assert.ok(tv.fits && tv.row>qhd.row,JSON.stringify(tv));
  await measureSettings(1280,720);
  await evaluate('closeNavMenu()');
  await until(()=>evaluate("window._navMenuPhase==='closed'"),'settings closes after resize');
  console.log('PASS settings geometry at 720p, 150% DPI, QHD, ultrawide and 4K');
  await evaluate(`
   window.testMedia=['Netflix','Twitch'].map(Name=>({
    Id:Name, Name, Type:'browser', GridImage:'native-assets/'+Name.toLowerCase()+'/grid.png'
   }));
   window.testSharingState=[window._doorpiUsers,window._doorpiIsAdmin,window._adminBlockedStoreIds];
   window._doorpiUsers=[{Id:'test',Name:'Teste'},{Id:'guest',Name:'Visitante'}];
   testHost({type:'currentUserUpdated',currentUserId:'test',user:window._doorpiUsers[0],
    isAdmin:true,blockedStoreIds:['epic']});
   _navMenuOpenAccountSharing('Netflix')`);
  await until(()=>evaluate("window._navMenuPhase==='open' && document.activeElement.dataset.appId==='Netflix'"),'account sharing list');
  assert.deepEqual(await evaluate(`(()=>{
   const keys=(...steps)=>steps.forEach(key=>_navMenuHandleKey(key));
   keys('ArrowDown','ArrowRight','ArrowDown','Enter','ArrowDown','ArrowDown','Enter');
   const save=document.getElementById('navSharingSave').getBoundingClientRect();
   return [document.querySelector('.nav-sharing-title').textContent,document.activeElement.dataset.userId,
    document.activeElement.getAttribute('aria-checked'),document.elementFromPoint(save.x+save.width/2,save.y+save.height/2)?.id];
  })()`),['Twitch','guest','true','navSharingSave'],'The selected app follows focus and Save remains visible at 720p');
  assert.deepEqual(await evaluate(`(()=>{
   _navMenuHandleKey('Escape');
   const app=document.activeElement.dataset.appId;
   _navMenuCycleSharingSubtab(1);
   const keys=(...steps)=>steps.forEach(key=>_navMenuHandleKey(key));
   keys('ArrowDown','ArrowRight','Enter','ArrowLeft','ArrowUp','ArrowDown','ArrowRight');
   const blocked=document.activeElement.getAttribute('aria-checked');
   _navMenuCycleSharingSubtab(-1);
   return [app,blocked,document.querySelector('.nav-sharing-user').getAttribute('aria-checked')];
  })()`),['Twitch','false','true'],'Store policy refresh and unsaved app selections survive tab navigation');
  await evaluate(`closeNavMenu();
   [window._doorpiUsers,window._doorpiIsAdmin,window._adminBlockedStoreIds]=window.testSharingState;
   delete window.testSharingState;delete window.testMedia;`);
  await until(()=>evaluate("window._navMenuPhase==='closed'"),'sharing closes');
  console.log('PASS account sharing navigation, store policy and draft selection');
  await evaluate(`
   window.testCard=document.createElement('button');
   testCard.className='card';
   testCard.innerHTML='<span class="title">Aplicativo de teste</span>';
   Object.assign(testCard.dataset,{channel:'media',appId:'demo',appType:'browser'});
   document.body.appendChild(testCard);
   _ctxMenuOpen(testCard,innerWidth-4,innerHeight-4);`);
  await until(()=>evaluate("document.activeElement.id==='ctxRuntimeAction'"),'web app menu');
  assert.ok(await evaluate(`(()=>{
   const menu=document.querySelector('.context-menu.visible');
   const items=getCtxMenuItems();
   const bounds=menu.getBoundingClientRect();
   return items.some(item=>item.id==='ctxControls') && items.every(item=>item.querySelector('svg')) &&
    bounds.right<=innerWidth && bounds.bottom<=innerHeight;
  })()`),'Context actions include icons and fit the viewport with Controls present');
  await evaluate(`_ctxMenuClose({restoreFocus:false});
   delete testCard.dataset.appId;
   Object.assign(testCard.dataset,{channel:'games',gameId:'demo-game',trailerType:'url',trailerSource:'https://example.test/video'});`);
  await until(()=>evaluate("!document.querySelector('.context-menu.visible')"),'context menu closed');
  await evaluate("_ctxMenuOpen(testCard,100,100);moveFocus('DOWN')");
  assert.equal(await evaluate('document.activeElement.id'),'ctxEdit');
  await evaluate("document.activeElement.click()");
  await until(()=>evaluate("document.activeElement.id==='editNameInput'"),'item editor');
  assert.deepEqual(await evaluate(`(()=>{
   const body=document.querySelector('.edit-modal-body');
   const fits=body.scrollHeight<=body.clientHeight+1;
   for(const direction of ['DOWN','DOWN','RIGHT','DOWN','RIGHT'])moveFocus(direction);
   const urlButton=document.activeElement.id;
   document.activeElement.click();
   const url=document.activeElement.value;
   moveFocus('UP');moveFocus('RIGHT');
   const removal=document.activeElement.id;
   document.activeElement.click();
   return [fits,urlButton,url,removal,document.activeElement.id,document.getElementById('editSaveBtn').hidden];
  })()`),[true,'editTrailerUrlBtn','https://example.test/video','editTrailerRemoveBtn','editTrailerUrlBtn',false],
   'Trailer URL is opt-in, removal retains focus and Save appears');
  await evaluate("_editModalClose();testCard.remove();delete window.testCard");
  await until(()=>evaluate("!document.querySelector('.edit-modal-overlay')"),'item editor closed');
  console.log('PASS context menu geometry, action icons and item editor navigation');
  // Reuse the same decoded file while changing only the monitor's pixel density.
  const showHero = (width,height,igdb) => evaluate(`(async()=>{
   const el=document.getElementById('heroImage');
   const src='data:image/svg+xml,'+encodeURIComponent('<svg xmlns="http://www.w3.org/2000/svg" width="${width}" height="${height}"/>');
   await crossfadeBanner(el,src,_heroReqId,true,${igdb});
   await el.decode();
  })()`);
  const heroBounds = () => evaluate(`(()=>{
   const el=document.getElementById('heroImage'),r=el.getBoundingClientRect();
   return [el.dataset.heroFrame || 'default',Math.round(r.width),Math.round(r.height),getComputedStyle(el).maskImage!=='none'];
  })()`);
  const setDensity = async deviceScaleFactor => {
   await client.send('Emulation.setDeviceMetricsOverride',{width:1280,height:720,deviceScaleFactor,mobile:false});
   await evaluate(`testHost({type:'displaySettings',systemDpiScale:${deviceScaleFactor},layoutScale:1})`);
  };
  await showHero(1280,720,true);
  assert.deepEqual(await heroBounds(),['full',1280,720,false]);
  await setDensity(2);
  await until(async()=>(await heroBounds())[0]==='banner','DPI change without a resize');
  assert.deepEqual(await heroBounds(),['banner',800,450,true]);
  // 1280×720 at 200% corresponds to a 2560×1440 monitor.
  await showHero(1920,1080,true);
  assert.deepEqual(await heroBounds(),['full',1280,720,false],'Full HD artwork fills QHD');
  await setDensity(3);
  assert.deepEqual(await heroBounds(),['full',1280,720,false],'Full HD artwork fills 4K');
  await setDensity(2);
  await showHero(1280,720,true);
  assert.deepEqual(await heroBounds(),['banner',800,450,true],'Returning to HD restores the smaller frame');
  await setDensity(1);
  await until(async()=>(await heroBounds())[0]==='full','original density restored');
  await showHero(400,240,true);
  assert.deepEqual(await heroBounds(),['inset',500,300,true]);
  await showHero(1920,620,false);
  assert.deepEqual(await heroBounds(),['default',1280,474,true],'The SteamGridDB frame clears previous limits');
  await evaluate("clearHero(true)");
  console.log('PASS adaptive backgrounds and DPI changes on Home');
  const pressController = mask => evaluate(`(async()=>{
    testHost({type:'nativeControllerSnapshot',connected:true,buttons:${mask},pressed:${mask}});
    await new Promise(resolve=>requestAnimationFrame(()=>requestAnimationFrame(resolve)));
    testHost({type:'nativeControllerSnapshot',connected:true,buttons:0,pressed:0});
    await new Promise(resolve=>requestAnimationFrame(resolve));
  })()`);
  await evaluate(`testHost({type:'installedAppsList',apps:
   ['Blender','Buckshot Roulette','Bun','Clone Hero','CozyGrove'].map((Name,i)=>({
    Name,Path:'C:/Demo/'+Name+'.exe',Source:i===0?'Steam':'Windows',IsAdded:i===1||i===4
   }))});openAddModal('games')`);
  await until(()=>evaluate("!!document.querySelector('#appList [data-name=\"Bun\"]')"),'installed apps');
  assert.equal(await evaluate(`(()=>{
   const filter=document.querySelector('#filterBar [data-source="Steam"]');
   filter.focus();
   const center=el=>{const r=el.getBoundingClientRect();return r.top+r.height/2};
   const centered=[...filter.children].every(el=>Math.abs(center(el)-center(filter))<2);
   moveFocus('UP');
   const field=document.getElementById('gameNameSearch');
   if(document.activeElement!==field) return false;
   moveFocus('DOWN');
   if(document.activeElement!==filter) return false;
   const bun=document.querySelector('#appList [data-name="Bun"]');
   bun.click();
   field.value='BÚN';
   field.dispatchEvent(new Event('input',{bubbles:true}));
   filter.click();
   if(!bun.hidden || !document.querySelector('#appList .app-search-empty')) return false;
   document.querySelector('#filterBar [data-source="all"]').click();
   const preserved=!bun.hidden && bun.classList.contains('selected') && getModalGroups().apps.length===1;
   bun.click();
   field.focus();
   return centered && preserved;
  })()`),true,'Name and store filters preserve selection and directional focus');
  await pressController(0x4000);
  await until(()=>evaluate("window._vkbIsOpen"),'search shortcut opens virtual keyboard');
  assert.equal(await evaluate("document.getElementById('gameNameSearch').value"),'BÚN');
  assert.equal(await evaluate("document.querySelector('.vkb-preview-label').textContent===t('searchInstalledByName')"),true);
  await pressController(0x2000);
  await until(()=>evaluate("!window._vkbIsOpen && document.activeElement.id==='gameNameSearch'"),'search focus restored');
  await pressController(0x2000);
  await until(()=>evaluate("document.activeElement.id==='gameNameSearch' && !document.activeElement.value"),'clear search');
  for(const list of ['appList','appListMedia']){
   if(list==='appListMedia'){
    await evaluate("switchTab('media-apps')");
    assert.equal(await evaluate("!!document.querySelector('#subview-web .web-app-preview')"),false);
    await evaluate('window._cycleMediaSubtab(1)');
   }
   assert.deepEqual(await evaluate(`(()=>{
    const list=document.getElementById('${list}');
    const bun=list.querySelector('[data-name="Bun"]'),clone=list.querySelector('[data-name="Clone Hero"]');
    clone.focus();
    const path=['UP','DOWN','RIGHT','DOWN','UP'].map(direction=>{
     moveFocus(direction);
     return document.activeElement.dataset.name || document.activeElement.id;
    });
    return [bun.offsetLeft===clone.offsetLeft && bun.offsetTop<clone.offsetTop,...path];
   })()`),[true,'Bun','Clone Hero','Clone Hero',list==='appList'?'btnSearch':'btnSearchMedia','Clone Hero']);
  }
  await evaluate("testHost({type:'nativeControllerSnapshot',connected:false});closeModal()");
  await sleep(750); // closeModal quarantines pointer input for 700 ms.
  await evaluate(`openAddModal('games'); switchTab('emulators');
    testHost({type:'emulatorsLoaded',emulators:[],catalog:[]});
    document.getElementById('emulatorAddButton').click();
    const field = (id,value) => {
      const input = document.getElementById(id);
      input.value=value;
      input.dispatchEvent(new Event('input',{bubbles:true}));
    };
    field('emulatorExecutablePath','C:/Demo/Emulator.exe');
    field('emulatorName','Emulador');
    field('emulatorLaunchTemplate','{exe} {rom}');
    advanceEmulatorSetup();
    testHost({type:'emulatorRomFolderSelected',slotId:0,path:'C:/Demo/ROMs'});
    advanceEmulatorSetup();`);
  await until(()=>evaluate("testMessages.some(m=>m.action==='previewEmulatorLibrary')"),'emulator scan starts');
  await evaluate(`window.romRequest=testMessages.findLast(m=>m.action==='previewEmulatorLibrary').requestId;
    testHost({type:'emulatorLibraryDiscovered',requestId:romRequest,games:[{Id:'rom',Name:'Mario Kart 8 Deluxe',RomPath:'C:/Demo/ROMs/game.rom'}]});
    testHost({type:'emulatorLibraryScanComplete',requestId:romRequest});
    testHost({type:'emulatorGameArtworkFound',requestId:'stale',gameId:'rom',gridUrl:'stale.png',completed:1,total:1});`);
  assert.equal(await evaluate("document.querySelector('.emulator-game-art img')===null"),true);
  await evaluate(`testHost({type:'emulatorGameArtworkFound',requestId:romRequest,gameId:'rom',gridUrl:'native-assets/doorpi-mark.png',completed:1,total:1});`);
  await until(()=>evaluate("document.querySelector('.emulator-game-art img')?.naturalWidth>0"),'emulator artwork loaded');
  await evaluate("advanceEmulatorSetup()");
  assert.deepEqual(await evaluate("testMessages.findLast(m=>m.action==='saveEmulatorConfiguration').games.map(g=>[g.name,g.gridUrl])"),
    [['Mario Kart 8 Deluxe','native-assets/doorpi-mark.png']]);
  await evaluate("closeModal()");
  console.log('PASS emulator artwork preview and save ignore obsolete scan responses');
  await until(()=>evaluate("!document.getElementById('addGameContainer').offsetHeight && Date.now() >= window._doorpiNativeDialogSuppressUntil"),'add dialog closes and releases pointer input');
  console.log('PASS name search, store filter focus, keyboard shortcut and list navigation');
  await evaluate(`openEmulatorDiscSelector({name:'Jogo de teste',
   emulatorDiscPaths:Array.from({length:12},(_,i)=>'Disco '+(i+1)+'.bin')},()=>{})`);
  await until(()=>evaluate("document.activeElement?.matches('.emulator-disc-option')"),'disc list focus');
  assert.equal(await evaluate(`(()=>{
   const previous=document.activeElement;
   const cancel=document.getElementById('emulatorDiscSelectorCancel');
   const visible=el=>{
    const r=el.getBoundingClientRect();
    return r.top>=0 && r.bottom<=innerHeight && el.contains(document.elementFromPoint(r.x+r.width/2,r.y+r.height/2));
   };
   if(!visible(cancel)) return false;
   for(let i=0;i<12;i++)
    document.activeElement.dispatchEvent(new KeyboardEvent('keydown',{key:'ArrowDown',bubbles:true,cancelable:true}));
   if(document.activeElement!==cancel || !visible(cancel)) return false;
   cancel.dispatchEvent(new KeyboardEvent('keydown',{key:'Tab',bubbles:true,cancelable:true}));
   return document.activeElement===previous && visible(previous);
  })()`),true,'Long disc lists keep Back visible and Tab wraps within the dialog');
  await evaluate("closeEmulatorDiscSelector(true)");
  await evaluate("testHost({type:'currentUserUpdated',currentUserId:'tester',user:{Id:'tester',Name:'Teste'}});openNavMenu(3)");
  await until(()=>evaluate("window._navMenuPhase==='open' && !!document.querySelector('[data-profile-tab=gaming]')"),'open profile');
  await evaluate("document.querySelector('[data-profile-tab=gaming]').click()");
  await until(()=>evaluate("!!document.querySelector('.nav-achievement-game-list')"),'games subview');
  const sample={AppId:17,Name:'Fixture',unlocked:1,total:40,medals:{gold:1},PlaytimeMinutes:60};
  await evaluate(`window.sampleIndex=${JSON.stringify(sample)};testHost({type:'steamProfileStatus',profileId:'tester',steamId:'demo',achievementIndex:[sampleIndex],achievementCount:1,medals:{gold:1}})`);
  await evaluate("document.querySelector('[data-game-row]').click()");
  await evaluate(`(()=>{
    const request=testMessages.findLast(m=>m.action==='steamProfileAchievements');
    testHost({type:'steamProfileAchievements',profileId:'tester',requestId:request.requestId,appId:17,total:40,items:Array.from({length:40},(_,i)=>({Name:'T'+i,ApiName:'T'+i}))});
  })()`);
  assert.ok(await evaluate(`(async()=>{
    const card=document.querySelector('[data-steam-focus=trophy-10]'), list=card.closest('.nav-achievement-detail-list');
    card.focus({preventScroll:true});list.scrollTop=70;const scroll=list.scrollTop;
    window.dispatchEvent(new CustomEvent('doorpi:profile-sync-message',{detail:{type:'profileSyncDataApplied',profileId:'tester'}}));
    testHost({type:'steamProfileStatus',profileId:'tester',achievementIndex:[sampleIndex],achievementCount:2});
    await new Promise(resolve=>setTimeout(resolve,100));
    return card.isConnected && document.activeElement===card && list.scrollTop===scroll;
  })()`),'Late Drive and Steam events retain the open trophy and scroll');
  console.log('PASS late Drive and Steam events retain the selected trophy');
  await evaluate("closeNavMenu()");
  await until(()=>evaluate("window._navMenuPhase==='closed'"),'profile closes');
  await evaluate("openNavMenu(3)");
  await until(()=>evaluate("!!document.getElementById('btnEditProfileHub')"),'profile editor entry');
  await evaluate("document.getElementById('btnEditProfileHub').click()");
  await until(()=>evaluate("!!document.querySelector('[data-open-page=sync]')"),'account settings');
  await client.send('Emulation.setDeviceMetricsOverride',{width:1600,height:900,deviceScaleFactor:1,mobile:false});
  const capture = async name => {
    const shot = await client.send('Page.captureScreenshot',{format:'png'});
    fs.writeFileSync(path.join(output,name+'.png'),Buffer.from(shot.data,'base64'));
  };
  const nav = key => evaluate("_navMenuHandleKey("+JSON.stringify(key)+")");
  const focused = () => evaluate("document.activeElement.dataset.openPage || document.activeElement.id");
  assert.equal(await focused(),'sync');
  await capture('account-directory');
  for (const [page,field] of [['identity','[data-art-part]'],['artwork','#navProfApi'],['privacy','#navProfPin']]) {
    await nav('ArrowDown');
    assert.equal(await focused(),page);
    await nav('Enter');
    assert.ok(await evaluate("document.querySelector("+JSON.stringify(field)+").getClientRects().length"));
    if (page === 'identity') {
      assert.equal(await focused(),'navProfName');
      await nav('ArrowDown'); await nav('ArrowRight');
      assert.equal(await evaluate("document.activeElement.dataset.artMode"),'game');
      await nav('ArrowDown');
      assert.equal(await evaluate("document.activeElement.dataset.artPart"),'cover');
    }
    await capture('account-'+page);
    await nav('Escape');
    assert.equal(await focused(),page);
  }
  for(let i=0;i<3;i++) await nav('ArrowUp');
  await nav('Enter');
  assert.equal(await focused(),'google');
  assert.equal(await evaluate("document.querySelector('[data-open-page=sync] small').textContent"),'Google Drive, Steam e RetroAchievements');
  assert.deepEqual(await evaluate(`(()=>{
    const row=document.getElementById('navDoorpiSocial');
    return [!!row,row.disabled,row.tabIndex,row.querySelector('.account-soon')?.textContent];
  })()`),[true,true,-1,'Em breve']);
  await evaluate("DoorpiSocialUi.show();testHost({type:'socialStatus',configured:true,sessionReady:true,name:'Demo'})");
  assert.deepEqual(await evaluate("[DoorpiSocialUi.isOpen(),testMessages.some(m=>/^(doorpiSocial|social)/.test(m.action))]"),[false,false]);
  await client.send('Emulation.setDeviceMetricsOverride',{width:2560,height:1440,deviceScaleFactor:1,mobile:false});
  await capture('account-services-release');
  for(const page of ['google','steam']) {
    if(page==='steam') await nav('ArrowDown');
    assert.equal(await focused(),page);
    await nav('Enter');
    await nav('Escape');
    assert.equal(await focused(),page);
  }
  await nav('Escape');
  assert.equal(await focused(),'sync');
  assert.deepEqual(await evaluate('testErrors'),[]);
  console.log('PASS Social shown as coming soon without interaction, Drive and Steam focus and return');

  // A separate WebView boot opts into the local Debug service.
  await client.send('Page.addScriptToEvaluateOnNewDocument',{source:'window.__doorpiSocialEnabled=true;'});
  await client.send('Page.navigate',{url:base+'/index.html?social=debug'});
  await until(()=>evaluate("location.search==='?social=debug' && document.readyState==='complete' && window.DoorpiIntro?.isComplete()"),'Debug document');
  await evaluate("testHost({type:'currentUserUpdated',currentUserId:'tester',user:{Id:'tester',Name:'Teste'}});openNavMenu(3)");
  await until(()=>evaluate("window._navMenuPhase==='open' && !!document.getElementById('btnEditProfileHub')"),'Debug profile');
  await evaluate("document.getElementById('btnEditProfileHub').click()");
  await until(()=>evaluate("!!document.getElementById('navDoorpiSocial')"),'Debug account settings');
  await nav('Enter');
  assert.equal(await focused(),'navDoorpiSocial');
  await evaluate("Promise.all(document.getAnimations().filter(a=>a.effect.getTiming().iterations===1).map(a=>a.finished.catch(()=>{})))");
  assert.ok(await evaluate("document.querySelector('.account-workspace .nav-editor-preview').getBoundingClientRect().width > innerWidth * .4"),'Profile artwork scales on QHD');
  await capture('account-services');
  await client.send('Emulation.setDeviceMetricsOverride',{width:1600,height:900,deviceScaleFactor:1,mobile:false});
  for(const page of ['google','steam']) {
    await nav('ArrowDown');
    assert.equal(await focused(),page);
    await nav('Enter');
    await nav('Escape');
    assert.equal(await focused(),page);
  }
  await nav('ArrowUp');await nav('ArrowUp');await nav('Enter');
  await evaluate("testHost({type:'socialStatus',request:testMessages.at(-1).request,configured:true,pending:1})");
  assert.equal(await evaluate("document.activeElement.type"),'email');
  await capture('account-social-login');
  await evaluate("DoorpiSocialUi.activate()");
  await until(()=>evaluate("window._vkbIsOpen"),'controller opens virtual keyboard for email');
  assert.equal(await evaluate(`(()=>{
    const start=document.activeElement;
    const rows=[...document.querySelectorAll('.vkb-overlay.visible .vkb-row')];
    if(rows.length!==6 || rows.slice(0,4).some(row=>row.children.length!==12)) return false;
    for(const key of rows[3].children){
      key.focus();
      for(const direction of ['DOWN','DOWN','UP','UP']) moveFocus(direction);
      if(document.activeElement!==key) return false;
    }
    start.focus();
    return true;
  })()`),true,'All keyboard columns survive a round trip through both command rows');
  const moveVkb = async () => {
    assert.equal(await evaluate("document.activeElement.dataset.key"),'q');
    await client.send('Input.dispatchKeyEvent',{type:'keyDown',key:'ArrowRight',code:'ArrowRight',windowsVirtualKeyCode:39});
    await client.send('Input.dispatchKeyEvent',{type:'keyUp',key:'ArrowRight',code:'ArrowRight',windowsVirtualKeyCode:39});
    assert.equal(await evaluate("document.activeElement.dataset.key"),'w','D-pad moves one key');
    await pressController(0x1000);
  };
  await moveVkb();
  assert.equal(await evaluate("document.querySelector('.doorpi-social-panel [type=email]').value.toLowerCase()"),'w');
  await pressController(0x0010);
  await until(()=>evaluate("!window._vkbIsOpen && document.activeElement.type==='email'"),'Start returns to email');
  await client.send('Input.dispatchKeyEvent',{type:'keyDown',key:'ArrowDown',code:'ArrowDown',windowsVirtualKeyCode:40});
  await client.send('Input.dispatchKeyEvent',{type:'keyUp',key:'ArrowDown',code:'ArrowDown',windowsVirtualKeyCode:40});
  assert.equal(await evaluate("document.activeElement.type"),'password','Directional navigation reaches password');
  await evaluate("DoorpiSocialUi.activate()");
  await until(()=>evaluate("window._vkbIsOpen"),'controller opens virtual keyboard for password');
  await moveVkb();
  assert.equal(await evaluate("document.querySelector('.doorpi-social-panel [type=password]').value.toLowerCase()"),'w');
  await pressController(0x2000);
  await until(()=>evaluate("!window._vkbIsOpen && document.activeElement.type==='password'"),'B returns to password');
  await evaluate("document.querySelector('.doorpi-social-panel [type=email]').value='test@example.test';document.querySelector('.doorpi-social-panel [type=password]').value='fixture';document.querySelector('.doorpi-social-panel form button').focus();DoorpiSocialUi.activate()");
  assert.deepEqual(await evaluate("[testMessages.at(-1).action,testMessages.at(-1).profileId,document.querySelector('.doorpi-social-panel [type=password]').value]"),['socialLogin','tester','']);
  await evaluate("testHost({type:'socialResult',request:testMessages.at(-1).request,ok:true,name:'Teste Social'})");
  assert.equal(await evaluate("document.activeElement.id"),'navDoorpiSocial','Success returns to the connection card');
  await evaluate("testHost({type:'catalogOpen',review:'fixture',games:[{name:'Jogo antigo'}]});testHost({type:'catalogMatches',review:'fixture',request:testMessages.at(-1).request,index:0,matches:[{id:17,name:'Jogo antigo',year:2001}]})");
  await evaluate("document.activeElement.dispatchEvent(new KeyboardEvent('keydown',{key:'ArrowRight',bubbles:true}));DoorpiSocialUi.activate()");
  assert.notEqual(await evaluate("testMessages.at(-1).action"),'catalogApply');
  await evaluate("DoorpiSocialUi.activate()");
  assert.deepEqual(await evaluate("[testMessages.at(-1).action,testMessages.at(-1).id]"),['catalogApply',17]);
  await evaluate("testHost({type:'catalogSaved',review:'fixture',index:0,error:''})");
  assert.equal(await evaluate("DoorpiSocialUi.isOpen()"),false,'Confirmed review closes without a desktop window');
  await evaluate("DoorpiSocialUi.show();testHost({type:'socialStatus',request:testMessages.at(-1).request,configured:true,sessionReady:true,name:'Perfil Social',pending:2})");
  assert.equal(await evaluate("document.querySelector('.doorpi-social-fields form').getClientRects().length"),0,'Linked profile opens without credentials');
  assert.equal(await evaluate("document.querySelector('[data-signin-heading]').textContent"),'Perfil Social');
  assert.equal(await evaluate("document.querySelector('[data-review]').hidden"),false);
  await evaluate("document.querySelector('[data-unlink]').click();DoorpiSocialUi.back()");
  assert.notEqual(await evaluate("testMessages.at(-1).action"),'socialUnlink','Cancel preserves the connection');
  await evaluate("document.querySelector('[data-unlink]').click();document.querySelector('[data-confirm]').click()");
  assert.equal(await evaluate("testMessages.at(-1).action"),'socialUnlink');
  await evaluate("testHost({type:'socialResult',request:testMessages.at(-1).request,ok:true,name:''})");
  assert.equal(await evaluate("document.querySelector('[data-social-account]').textContent"),'Sincronizar histórico de jogos');
  assert.deepEqual(await evaluate('testErrors'),[]);
  console.log('PASS account sections, controller sign-in, virtual keyboard, focus restoration and in-app catalog review');
  await client.send('Browser.close');
 }finally{client?.close();if(chrome&&chrome.exitCode===null)chrome.kill();server.closeAllConnections();server.close();}
})().catch(e=>{console.error(e);process.exitCode=1;});
