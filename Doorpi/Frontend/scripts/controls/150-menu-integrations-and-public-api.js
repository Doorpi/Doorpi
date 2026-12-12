    function handleKey(event) { if(!state.overlay||window._vkbIsOpen)return; const dir={ArrowUp:'UP',ArrowDown:'DOWN',ArrowLeft:'LEFT',ArrowRight:'RIGHT'}[event.key]; if(dir){event.preventDefault();event.stopImmediatePropagation();navigate(dir);return;} if(event.key==='Enter'||event.key===' '){if(document.activeElement?.matches('input:not([type="range"]),select'))return;event.preventDefault();event.stopImmediatePropagation();activate();return;} if(event.key==='Escape'||event.key==='Backspace'){if(document.activeElement?.matches('input:not([type="range"])'))return;event.preventDefault();event.stopImmediatePropagation();back();} }

    function contextTarget(card) {
        if(!card || card.dataset.channel==='games' || card.closest('#gamesGrid'))return null; const store=!!card.closest('#storesGrid')||card.dataset.channel==='stores'; if(store){const id=card.dataset.appId||card.dataset.id||card.dataset.appUrl||'';const name=card.querySelector('.title,.nav-vertical-card-title')?.textContent?.trim()||id;return id?{kind:'store',id,name}:null;}
        const media=card.hasAttribute('data-app-id')||!!card.closest('#mediaGrid')||card.dataset.channel==='media'; if(!media)return null; const id=card.dataset.appId||card.dataset.appUrl||'';const name=card.querySelector('.title,.nav-vertical-card-title')?.textContent?.trim()||id;return id?{kind:'media',id,name}:null;
    }
    window.DoorpiControls={open,contextTarget,close,back,navigate,activate,switchTab,controllerIcon:controllerSvg,isOpen:()=>!!state.overlay,isCapturing:()=>!!state.capture||state.captureSuppressed};
    window.chrome?.webview?.addEventListener('message',receive); window.addEventListener('keydown',handleKey,true); window.addEventListener('doorpi:layout-scale-changed',syncOverlayViewport);
    installStyles();
})();
