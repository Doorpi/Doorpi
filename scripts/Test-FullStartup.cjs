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
 let chrome,client;
 const server=http.createServer((req,res)=>{
  let pathname=decodeURIComponent(new URL(req.url,'http://localhost').pathname);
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
     if(address.startsWith('https://data.local/'))return Promise.resolve(new Response('[]',{headers:{'Content-Type':'application/json'}}));
     return originalFetch(url,...args);
    };
    window.__doorpiConsoleShellExplorerReady=true;
   }
  `});
  await client.send('Page.navigate',{url:base+'/index.html'});
  await until(()=>evaluate("document.readyState==='complete'&&typeof showUserPicker==='function'"),'full document');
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
  await client.send('Browser.close');
 }finally{client?.close();if(chrome&&chrome.exitCode===null)chrome.kill();server.closeAllConnections();server.close();}
})().catch(e=>{console.error(e);process.exitCode=1;});
