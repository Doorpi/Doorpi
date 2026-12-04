    async function waitForNativePresentationRelease() {
        state.prepared = true;
        if (window.__doorpiBootstrapManaged !== true || window.__doorpiPresentationReleased === true) return;
        await new Promise(resolve => {
            const released = () => {
                window.removeEventListener('doorpi:boot-presentation-released', released);
                resolve();
            };
            window.addEventListener('doorpi:boot-presentation-released', released);
            if (window.__doorpiPresentationReleased === true) released();
        });
    }

    function introVolume() {
        const value = window.DoorpiSoundSettings?.getInternalVolumes?.().intro;
        return value === undefined ? 1 : value / 100;
    }

    function mountIntroFrame() {
        const iframe = document.createElement('iframe');
        iframe.id = 'doorpiIntroFrame';
        iframe.setAttribute('sandbox', 'allow-scripts allow-same-origin');
        iframe.setAttribute('allow', 'autoplay');
        iframe.setAttribute('tabindex', '-1');
        iframe.title = state.config.name || 'Doorpi';
        iframe.src = state.config.entryUrl;
        iframe.addEventListener('load', () => postIntroVolume(introVolume()), { once: true });
        state.iframe = iframe;
        (document.getElementById('doorpiBootCurtain') || document.body).appendChild(iframe);
    }

    function prepareFilm() {
        return new Promise(resolve => {
            const timer = window.setTimeout(() => state.framePrepared?.(false), 10000);
            state.framePrepared = ok => {
                window.clearTimeout(timer);
                state.framePrepared = null;
                resolve(ok);
            };
            mountIntroFrame();
        });
    }

    function armPlaybackTimeout() {
        window.clearTimeout(state.completeTimer);
        const timeout = Math.max(1000, Number(state.config.fallbackTimeoutMs ?? state.config.durationMs ?? 12000));
        state.completeTimer = window.setTimeout(() => {
            createAmbient();
            completeIntro('timeout');
        }, timeout);
    }

    async function start() {
        if (state.started) return;
        state.started = true;
        injectStyles();
        installInputGuards();
        if (isNativeIntroMode()) {
            await waitForConsoleShellReady();
            state.config = { ...DEFAULT_CONFIG, enabled: false, exitFadeMs: 0 };
            state.prepared = true;
            if (window.__doorpiNativeIntroComplete === true) {
                createNativeHandoffAmbient();
                completeIntro('native-ready', true);
            }
            return;
        }

        window.addEventListener('message', handleIntroMessage);
        const shellReady = waitForConsoleShellReady();
        state.config = await fetchIntroConfig();
        const shouldPlay = state.config.enabled && !window.__doorpiSkipBootIntro;
        const filmReady = shouldPlay && state.config.preparedPlayback ? await prepareFilm() : true;
        await shellReady;
        await waitForNativePresentationRelease();
        state.released = true;
        if (!shouldPlay || window.__doorpiSkipBootIntro || !filmReady) {
            completeIntro(filmReady ? 'disabled-or-session-recovery' : 'media-unavailable', true);
            return;
        }
        if (state.skipRequested && isInitialUiReadyForSkip() && skipIntro()) return;
        if (state.config.preparedPlayback) {
            state.iframe.contentWindow.postMessage({ type: 'doorpi:intro:start', volume: introVolume() }, location.origin);
        } else {
            mountIntroFrame();
        }
        armPlaybackTimeout();
    }
