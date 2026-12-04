    function runAfterIntro(callback) {
        if (state.finishDispatched) { callback(); return; }
        state.waiters.push(callback);
    }

    function handleIntroMessage(event) {
        const data = event.data;
        if (!data || (typeof data !== 'object' && typeof data !== 'string')) return;
        const type = typeof data === 'string' ? data : data.type;
        if (type?.startsWith?.('doorpi:intro:')) {
            if (!state.iframe || event.source !== state.iframe.contentWindow) return;
            if (type === 'doorpi:intro:prepared' || type === 'doorpi:intro:error') {
                state.framePrepared?.(type === 'doorpi:intro:prepared');
            }
            if (!state.released || state.completed) return;
            if (type === 'doorpi:intro:progress' && state.config?.preparedPlayback && Number.isFinite(data.time)
                && data.time > state.playbackTime) {
                state.playbackTime = data.time;
                armPlaybackTimeout();
            }
        }

        if (type === 'doorpi:intro:handoff') {
            createAmbient(typeof data === 'object' ? data.handoff : {});
            if (state.config?.revealOnHandoff) completeIntro('message');
        }
        else if (type === 'doorpi:intro:complete') completeIntro('message');
        else if (type === 'doorpi:intro:error') { state.failed = true; completeIntro('error'); }
        else if (type === 'nativeBootIntroComplete') {
            window.__doorpiNativeIntroComplete = true;
            if (isNativeIntroMode()) {
                createNativeHandoffAmbient();
                completeIntro('native', true);
            }
        }
    }

    function handleHostMessage(event) {
        let data = event.data;
        try {
            if (typeof data === 'string') data = JSON.parse(data);
        } catch { return; }
        if (!data || typeof data !== 'object') return;

        if (data.type === 'bootModeState') {
            state.bootMode = Number(data.mode || 0);
            window.__doorpiBootMode = state.bootMode;
            return;
        }

        if (data.type === 'nativeBootIntroComplete') {
            window.__doorpiNativeIntroComplete = true;
            if (isNativeIntroMode()) {
                createNativeHandoffAmbient();
                completeIntro('native', true);
            }
            return;
        }

        if (data.type === 'consoleShellExplorerReady') {
            state.consoleExplorerReady = true;
            window.__doorpiConsoleShellExplorerReady = true;
            window.dispatchEvent(new CustomEvent('doorpi:console-shell-ready'));
            if (state.completed && !state.finishDispatched && !state.customRevealActive) {
                finalizeIntroCompletion('system-ready');
            }
            return;
        }

        if (data.type === 'consoleShellIntroSkippable') {
            state.consoleIntroSkippable = true;
            window.__doorpiConsoleShellIntroSkippable = true;
        }
    }

    function postIntroVolume(value) {
        const safe = Math.max(0, Math.min(1, Number(value) || 0));
        try {
            state.iframe?.contentWindow?.postMessage({ type: 'doorpi:intro:set-volume', volume: safe }, '*');
        } catch { }
    }

