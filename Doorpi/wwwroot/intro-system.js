(function () {
    const DEFAULT_CONFIG = {
        enabled: true,
        preparedPlayback: true,
        entryUrl: 'intros/assinatura/index.html',
        name: 'Doorpi Intro',
        durationMs: 1940,
        fallbackTimeoutMs: 5000,
        exitFadeMs: 520,
        handoff: {
            background: '#0b1232',
            vignette: 'radial-gradient(circle at 50% 50%, transparent 28%, rgba(0, 0, 18, 0.66) 92%)',
            colors: [
                'rgba(42,58,170,0.68)', 'rgba(28,78,185,0.62)',
                'rgba(62,46,150,0.64)', 'rgba(20,96,165,0.58)',
                'rgba(76,58,176,0.56)', 'rgba(28,112,178,0.54)',
                'rgba(92,122,178,0.42)', 'rgba(68,96,194,0.48)'
            ]
        }
    };

    const state = {
        started: false,
        prepared: false,
        completed: false,
        failed: false,
        config: null,
        iframe: null,
        framePrepared: null,
        released: false,
        playbackTime: -1,
        completeTimer: null,
        waiters: [],
        handoffActive: false,
        ambient: null,
        ambientRaf: 0,
        ambientBlobs: [],
        inputHandlersInstalled: false,
        handoffConfig: null,
        handoffStyleEl: null,
        handoffBodyClasses: [],
        bootMode: Number(window.__doorpiBootMode || 0),
        nativeIntro: window.__doorpiUseNativeIntro === true,
        consoleIntroSkippable: window.__doorpiConsoleShellIntroSkippable === true,
        consoleExplorerReady: window.__doorpiConsoleShellExplorerReady === true,
        systemPrepOverlay: null,
        finishDispatched: false,
        customRevealActive: false,
        pendingInitialDestination: '',
        pendingSetup: null,
        skipRequested: false
    };

    async function fetchIntroConfig() {
        const choice = window.__doorpiIntroChoice;
        if (choice?.id === 'none') return { enabled: false };
        if (choice?.id === 'custom') return {
            ...DEFAULT_CONFIG, customVideo: true, fallbackTimeoutMs: 12000, handoff: { enabled: false },
            entryUrl: 'intros/custom-video.html?video=' + encodeURIComponent(choice.file)
        };
        try {
            let activeData;
            if (choice?.id) activeData = { manifest: choice.id + '/manifest.json' };
            else {
                const activeRes = await fetch('intros/active-intro.json', { cache: 'no-store' });
                if (!activeRes.ok) return DEFAULT_CONFIG;
                activeData = await activeRes.json();
            }

            // 2. Se a intro foi desligada
            if (activeData.enabled === false) {
                return { enabled: false };
            }

            if (!activeData.manifest) return DEFAULT_CONFIG;

            // 3. Monta a URL do manifest.json sempre apontando para app.local
            let manifestUrl = activeData.manifest;
            if (!manifestUrl.startsWith('http')) {
                manifestUrl = `intros/${manifestUrl}`;
            }

            // 4. Lê o manifest da intro escolhida
            const manifestRes = await fetch(manifestUrl, { cache: 'no-store' });
            if (!manifestRes.ok) return DEFAULT_CONFIG;

            const manifest = await manifestRes.json();

            // 5. Calcula o caminho final
            const baseUrl = manifestUrl.substring(0, manifestUrl.lastIndexOf('/'));
            const entryUrl = `${baseUrl}/${manifest.entry || 'index.html'}`;

            return {
                ...DEFAULT_CONFIG,
                ...manifest,
                preparedPlayback: manifest.preparedPlayback === true,
                entryUrl: entryUrl,
                handoff: {
                    ...DEFAULT_CONFIG.handoff,
                    ...(manifest.handoff || {})
                }
            };
        } catch (e) {
            console.warn("[Doorpi Intro] Falha ao ler active.json. Acionando Fallback (Assinatura curta).", e);
            return DEFAULT_CONFIG;
        }
    }

    function classListFrom(value) {
        return String(value || '').split(/\s+/).map(item => item.trim()).filter(item => /^[a-zA-Z0-9_-]+$/.test(item));
    }

    function injectStyles() {
        if (!document.head || document.getElementById('doorpiIntroSystemStyles')) return;
        const style = document.createElement('style');
        style.id = 'doorpiIntroSystemStyles';
        style.textContent = `
            #doorpiIntroFrame {
                position: fixed; inset: 0; width: 100%; height: 100%; border: 0;
                z-index: 99999; background: #020309; color-scheme: dark;
                transition: opacity 520ms cubic-bezier(0.4, 0, 0.2, 1);
            }
            #doorpiIntroSystemPrep {
                position: fixed; inset: 0; z-index: 2147483647;
                display: flex; flex-direction: column; align-items: center; justify-content: center;
                gap: 16px; background: #020309; color: #fff; opacity: 0;
                transition: opacity 220ms ease; pointer-events: all;
            }
            #doorpiIntroSystemPrep.visible { opacity: 1; }
            #doorpiIntroSystemPrep .prep-spinner {
                width: 38px; height: 38px; border-radius: 50%;
                border: 2px solid rgba(255,255,255,.16);
                border-top-color: rgba(255,255,255,.88);
                border-right-color: rgba(255,255,255,.48);
                animation: doorpiIntroPrepSpin .82s linear infinite;
            }
            #doorpiIntroSystemPrep .prep-title {
                font-size: clamp(1.7rem, 3.4vw, 3.8rem);
                font-weight: 300; line-height: 1; letter-spacing: 0;
            }
            #doorpiIntroSystemPrep .prep-sub {
                color: rgba(255,255,255,.58); font-size: clamp(.86rem, 1.15vw, 1.08rem);
                text-transform: uppercase; letter-spacing: .1em; font-weight: 650;
            }
            @keyframes doorpiIntroPrepSpin { to { transform: rotate(360deg); } }
            #doorpiIntroAmbient {
                position: fixed; inset: 0; z-index: 9100; overflow: hidden; pointer-events: none;
                background: var(--doorpi-intro-bg, #0b1232); opacity: 0; transition: opacity 900ms ease;
            }
            #doorpiIntroAmbient.is-active { opacity: 1; }
            #doorpiIntroAmbient.is-ending { opacity: 0; }
            .doorpi-intro-ambient-blob { position: absolute; border-radius: 50%; filter: blur(34px); will-change: transform; transform: translate3d(0, 0, 0); }
            .doorpi-intro-ambient-vig { position: absolute; inset: 0; z-index: 2; background: var(--doorpi-intro-vignette, radial-gradient(circle at 50% 50%, transparent 28%, rgba(0,0,18,0.66) 92%)); }

            body.doorpi-intro-handoff-active .doorpi-user-overlay.doorpi-intro-handoff,
            body.doorpi-intro-handoff-active #setupContainer.doorpi-intro-handoff { 
                background: transparent !important;
                background-image: none !important;
                backdrop-filter: none !important;
                -webkit-backdrop-filter: none !important;
                animation: none !important;
                opacity: 1 !important;
            }

            /* Animação de Surgimento do Fundo Estática */
            body.doorpi-intro-handoff-active .doorpi-user-overlay.doorpi-intro-handoff .doorpi-user-panel {
                animation: none !important;
                filter: none !important;
                opacity: 1 !important;
            }

            body.doorpi-intro-handoff-active #setupContainer.doorpi-intro-handoff .setup-form { 
                /* Garante que a escala parta do centro exato */
                transform-origin: center center !important;
                /* 1.2s para uma entrada suave */
                animation: doorpiIntroUserPanelIn 1.2s cubic-bezier(0.16, 1, 0.3, 1) both; 
            }

            @keyframes doorpiIntroUserPanelIn { 
                from { 
                    opacity: 0; 
                    /* Forçamos o Y em 0 para anular qualquer estilo do sistema base que cause movimento */
           
                    filter: blur(8px) brightness(0.6);
                } 
                to { 
                    opacity: 1; 
                    filter: blur(0) brightness(1);
                } 
            }
`;
        document.head.appendChild(style);
    }

    function revealMainSystemUI() {
        const ui = document.getElementById('doorpi-app-ui');
        if (ui && ui.style.display === 'none') {
            ui.style.display = 'block';
            void ui.offsetWidth;
            ui.style.opacity = '1';
            document.body.style.background = '#0b1232';
        }
    }

    function flushWaiters() {
        const waiters = state.waiters.splice(0);
        for (const waiter of waiters) { try { waiter(); } catch (err) { } }
    }

    function isElementReady(el) {
        if (!el) return false;
        const style = window.getComputedStyle?.(el);
        if (style && (style.display === 'none' || style.visibility === 'hidden')) return false;
        return el.offsetWidth > 0 && el.offsetHeight > 0;
    }

    function isInitialUiReadyForSkip() {
        if (state.pendingInitialDestination) return true;
        if (window.__doorpiInitialUiReady === true) return true;
        if (window._doorpiUserSessionReady === true) return true;
        if (isElementReady(document.getElementById('doorpiUserPicker'))) return true;
        if (isElementReady(document.getElementById('setupContainer'))) return true;
        return false;
    }

    function isInitialDestinationVisible() {
        return isElementReady(document.getElementById('doorpiUserPicker')) ||
            isElementReady(document.getElementById('setupContainer')) || window._doorpiUserSessionReady === true;
    }

    function isConsoleShellMode() {
        return Number(state.bootMode || window.__doorpiBootMode || 0) === 2;
    }

    function isNativeIntroMode() {
        return state.nativeIntro === true || window.__doorpiUseNativeIntro === true;
    }

    function isConsoleShellPending() {
        return isConsoleShellMode() && state.consoleExplorerReady !== true && window.__doorpiConsoleShellExplorerReady !== true;
    }

    function isConsoleShellSkipPending() {
        return isConsoleShellMode() &&
            state.consoleExplorerReady !== true &&
            window.__doorpiConsoleShellExplorerReady !== true &&
            state.consoleIntroSkippable !== true &&
            window.__doorpiConsoleShellIntroSkippable !== true;
    }

    function needsSystemPrepWait() {
        return isConsoleShellPending();
    }

    function getSystemPrepText() {
        const lang = String(navigator.language || navigator.userLanguage || '').toLowerCase();
        if (lang.startsWith('pt')) {
            return {
                title: 'Preparando sistema',
                subtitle: 'Aguardando ambiente do Windows'
            };
        }
        return {
            title: 'Preparing system',
            subtitle: 'Waiting for Windows environment'
        };
    }

    function showSystemPrepOverlay() {
        let overlay = state.systemPrepOverlay || document.getElementById('doorpiIntroSystemPrep');
        if (!overlay) {
            const text = getSystemPrepText();
            overlay = document.createElement('div');
            overlay.id = 'doorpiIntroSystemPrep';
            overlay.innerHTML = `
                <div class="prep-spinner" aria-hidden="true"></div>
                <div class="prep-title">${text.title}</div>
                <div class="prep-sub">${text.subtitle}</div>
            `;
            document.body.appendChild(overlay);
        }
        state.systemPrepOverlay = overlay;
        overlay.style.display = 'flex';
        requestAnimationFrame(() => overlay.classList.add('visible'));
    }

    function hideSystemPrepOverlay() {
        const overlay = state.systemPrepOverlay || document.getElementById('doorpiIntroSystemPrep');
        if (!overlay) return;
        overlay.classList.remove('visible');
        setTimeout(() => {
            if (!overlay.classList.contains('visible')) overlay.remove();
        }, 240);
        state.systemPrepOverlay = null;
    }

    function notifyHostIntroReadyForFocus(reason) {
        const send = () => {
            try {
                window.chrome?.webview?.postMessage(JSON.stringify({
                    action: 'introSystemReadyForFocus',
                    reason: String(reason || 'complete')
                }));
            } catch { }
        };

        requestAnimationFrame(() => requestAnimationFrame(send));
    }

    function finalizeIntroCompletion(reason) {
        if (state.finishDispatched) return;
        state.finishDispatched = true;
        window._doorpiIntroInputBlockUntil = performance.now() + 450;
        window.quarantineDoorpiGamepadActions?.(600);
        hideSystemPrepOverlay();
        if (!state.handoffActive) {
            revealMainSystemUI();
        }
        flushWaiters();
        window.dispatchEvent(new CustomEvent('doorpi:intro-complete', { detail: { reason } }));
        notifyHostIntroReadyForFocus(reason);
    }

    function completeIntro(reason = 'complete', immediate = false) {
        if (state.completed) return;
        state.completed = true;
        window.clearTimeout(state.completeTimer);

        const iframe = state.iframe;
        const surface = document.getElementById('doorpiBootCurtain') || iframe;
        if (surface && state.config?.customVideo && reason === 'message' && !immediate &&
            !window.matchMedia?.('(prefers-reduced-motion: reduce)').matches && !needsSystemPrepWait()) {
            revealAfterCustomIntro(surface, iframe, reason);
            return;
        }
        // The destination is already composed behind the iframe. Skip uses the
        // same short dissolve as completion instead of tearing away the cover.
        const pickerReady = isElementReady(document.getElementById('doorpiUserPicker'));
        const reducedMotion = window.matchMedia?.('(prefers-reduced-motion: reduce)').matches;
        const fadeMs = reducedMotion || immediate ? 0
            : reason === 'skip' ? 180
            : Math.max(0, Number(state.config?.exitFadeMs ?? (pickerReady ? 320 : 520)));
        const fromHandoff = state.config?.revealOnHandoff && reason === 'message';
        window._doorpiIntroInputBlockUntil = performance.now() + fadeMs + 450;

        const finish = () => {
            // Keep the final musical decay under the picker. Skips silence it immediately.
            if (surface && iframe && (state.config?.preparedPlayback || fromHandoff) && !state.config.customVideo && reason === 'message') {
                surface.style.visibility = 'hidden';
                window.setTimeout(() => surface.remove(), 2600);
            } else {
                surface?.remove();
            }
            state.iframe = null;
            if (needsSystemPrepWait()) {
                showSystemPrepOverlay();
                return;
            }
            finalizeIntroCompletion(reason);
        };

        const fadeOut = () => {
            if (!surface || fadeMs <= 0) { finish(); return; }
            window._doorpiIntroInputBlockUntil = performance.now() + fadeMs + 450;
            surface.style.transition = `opacity ${fadeMs}ms cubic-bezier(.4,0,.2,1)`;
            surface.style.opacity = '0';
            surface.style.pointerEvents = 'none';
            window.setTimeout(finish, fadeMs);
        };

        if (fromHandoff && fadeMs > 0 && !needsSystemPrepWait() && !isInitialDestinationVisible()) {
            showPendingIntroSetup();
            afterInitialDestinationPaint(fadeOut, 900);
        } else fadeOut();
    }

    function afterInitialDestinationPaint(reveal, maxWait) {
        const deadline = performance.now() + maxWait;
        const check = () => {
            if (!isInitialDestinationVisible() && performance.now() < deadline) {
                setTimeout(check, 30);
                return;
            }
            requestAnimationFrame(() => requestAnimationFrame(reveal));
        };
        check();
    }

    function revealAfterCustomIntro(surface, iframe, reason) {
        // The player has already faded to the same black as the curtain.
        if (iframe !== surface) iframe?.remove();
        surface.style.background = '#020309';
        state.iframe = null;
        state.customRevealActive = true;
        revealMainSystemUI();
        showPendingIntroSetup();
        window._doorpiIntroInputBlockUntil = performance.now() + 1380;
        afterInitialDestinationPaint(() => {
            surface.style.transition = 'opacity 360ms ease-out';
            surface.style.opacity = '0';
            setTimeout(() => {
                surface.remove();
                state.customRevealActive = false;
                finalizeIntroCompletion(reason);
            }, 360);
        }, 1000);
    }

    function showPendingIntroSetup() {
        const open = state.pendingSetup;
        state.pendingSetup = null;
        open?.();
    }

    function clearHandoffAssets() {
        state.handoffStyleEl?.remove();
        state.handoffStyleEl = null;
        if (state.handoffBodyClasses.length) {
            document.body.classList.remove(...state.handoffBodyClasses);
            state.handoffBodyClasses = [];
        }
    }

    function injectHandoffAssets(cfg) {
        clearHandoffAssets();
        const userPicker = cfg.userPicker || {};
        const bodyClasses = [...classListFrom(cfg.bodyClass), ...classListFrom(cfg.bodyClasses), ...classListFrom(userPicker.bodyClass), ...classListFrom(userPicker.bodyClasses)];

        if (bodyClasses.length) {
            document.body.classList.add(...bodyClasses);
            state.handoffBodyClasses = bodyClasses;
        }

        const cssText = userPicker.css || cfg.css || '';
        const cssFile = userPicker.style || userPicker.cssFile || cfg.style || cfg.cssFile || '';

        if (cssText) {
            const style = document.createElement('style');
            style.id = 'doorpiIntroHandoffStyle';
            style.textContent = String(cssText);
            document.head.appendChild(style);
            state.handoffStyleEl = style;
        } else if (cssFile) {
            const link = document.createElement('link');
            link.id = 'doorpiIntroHandoffStyle';
            link.rel = 'stylesheet';
            link.href = cssFile;
            document.head.appendChild(link);
            state.handoffStyleEl = link;
        }
    }

    function syncExistingUserPickerHandoffClasses() {
        const overlay = document.getElementById('doorpiUserPicker');
        if (!overlay) return;
        const cfg = state.handoffConfig || {};
        const userPicker = cfg.userPicker || {};
        const transparent = userPicker.transparentBackdrop ?? cfg.transparentBackdrop ?? true;
        if (!transparent) return;
        overlay.classList.add('doorpi-intro-handoff');
        classListFrom(userPicker.className || userPicker.class || cfg.userPickerClass)
            .forEach(cls => overlay.classList.add(cls));
    }

    const AMBIENT_BLOB_MOTION = [
        { size: 0.94, angle: 5.12, speed: 11.2, wander: -0.006 },
        { size: 1.06, angle: 4.06, speed: 9.4, wander: 0.005 },
        { size: 0.88, angle: 5.84, speed: 12.1, wander: -0.004 },
        { size: 1.12, angle: 2.56, speed: 8.8, wander: 0.006 },
        { size: 0.78, angle: 0.68, speed: 10.6, wander: 0.004 },
        { size: 1.00, angle: 1.88, speed: 9.8, wander: -0.005 },
        { size: 0.82, angle: 3.34, speed: 11.6, wander: 0.003 },
        { size: 0.98, angle: 0.12, speed: 8.6, wander: -0.004 }
    ];

    function createAmbient(handoff = {}) {
        if (state.handoffActive) return;
        const cfg = { ...(state.config?.handoff || {}), ...handoff, userPicker: { ...(state.config?.handoff?.userPicker || {}), ...(handoff.userPicker || {}) } };
        if (cfg.enabled === false) return;

        state.handoffConfig = cfg;
        state.handoffActive = true;
        document.body.classList.add('doorpi-intro-handoff-active');
        injectHandoffAssets(cfg);
        syncExistingUserPickerHandoffClasses();

        if (cfg.ambient === false || cfg.ambient === 'none') return;
        const colors = Array.isArray(cfg.colors) && cfg.colors.length ? cfg.colors : DEFAULT_CONFIG.handoff.colors;

        const layer = document.createElement('div');
        layer.id = 'doorpiIntroAmbient';
        layer.style.setProperty('--doorpi-intro-bg', cfg.background || '#0b1232');
        if (cfg.vignette) layer.style.setProperty('--doorpi-intro-vignette', cfg.vignette);
        layer.innerHTML = '<div class="doorpi-intro-ambient-vig"></div>';
        document.body.appendChild(layer);

        state.ambientBlobs = [];

        const cx = window.innerWidth / 2, cy = window.innerHeight / 2;
        const ratio = Math.max(1, window.innerWidth / Math.max(1, window.innerHeight));
        const pickerReady = document.body.classList.contains('user-picker-open');
        state.ambient = layer;
        if (pickerReady) {
            // Paint the static destination before the intro cover starts fading.
            layer.style.transitionDuration = '0ms';
            layer.classList.add('is-active');
        } else requestAnimationFrame(() => layer.classList.add('is-active'));
        if (state.ambientBlobs.length) runAmbientPhysics();
    }

    function createNativeHandoffAmbient() {
        createAmbient({
            background: '#0b1232',
            vignette: 'radial-gradient(circle at 50% 50%, transparent 28%, rgba(0,0,18,0.66) 92%)',
            colors: [
                'rgba(42,58,170,0.68)', 'rgba(28,78,185,0.62)',
                'rgba(62,46,150,0.64)', 'rgba(20,96,165,0.58)',
                'rgba(76,58,176,0.56)', 'rgba(28,112,178,0.54)',
                'rgba(92,122,178,0.42)', 'rgba(68,96,194,0.48)'
            ],
            userPicker: {
                transparentBackdrop: true
            }
        });
    }

    function waitForConsoleShellReady() {
        if (!isConsoleShellPending()) return Promise.resolve();
        showSystemPrepOverlay();
        return new Promise(resolve => {
            const done = () => {
                if (isConsoleShellPending()) return;
                window.removeEventListener('doorpi:console-shell-ready', done);
                hideSystemPrepOverlay();
                resolve();
            };
            window.addEventListener('doorpi:console-shell-ready', done);
        });
    }

    function skipIntro() {
        if (!state.started || state.completed) return false;
        if (!state.released && !isNativeIntroMode()) {
            state.skipRequested = true;
            return true;
        }
        if (!isInitialUiReadyForSkip()) {
            // O Start pode chegar antes de o host informar se o destino inicial
            // é o seletor de usuário ou o setup. Memorize a intenção e conclua o
            // salto assim que essa tela estiver preparada.
            state.skipRequested = true;
            return true;
        }
        state.skipRequested = false;
        if (isNativeIntroMode()) {
            try {
                window.chrome?.webview?.postMessage(JSON.stringify({ action: 'nativeIntroSkip' }));
            } catch { }
            return true;
        }
        if (isConsoleShellSkipPending()) return false;
        createAmbient();
        completeIntro('skip');
        return true;
    }

    function installInputGuards() {
        if (state.inputHandlersInstalled) return;
        state.inputHandlersInstalled = true;
        const keyGuard = (e) => {
            if (!state.started || (state.completed && !state.customRevealActive)) return;
            e.preventDefault();
            e.stopImmediatePropagation();
        };
        const clickGuard = (e) => {
            if (!state.started || (state.completed && !state.customRevealActive)) return;
            e.preventDefault();
            e.stopPropagation();
        };
        document.addEventListener('keydown', keyGuard, true);
        document.addEventListener('click', clickGuard, true);
    }

    function runAmbientPhysics() {
        if (!state.ambient || !state.handoffActive) return;
        const w = window.innerWidth, h = window.innerHeight;

        for (const blob of state.ambientBlobs) {
            if (blob.phase === 'burst') {
                blob.vx *= 0.985; blob.vy *= 0.985; blob.x += blob.vx; blob.y += blob.vy;
                const margin = blob.size * 0.4;
                if (blob.x < -margin) { blob.x = -margin; blob.vx *= -1; }
                if (blob.x > w + margin) { blob.x = w + margin; blob.vx *= -1; }
                if (blob.y < -margin) { blob.y = -margin; blob.vy *= -1; }
                if (blob.y > h + margin) { blob.y = h + margin; blob.vy *= -1; }
                if (Math.hypot(blob.vx, blob.vy) < 0.45) blob.phase = 'wander';
            } else {
                blob.wanderAngle += blob.wanderDelta || 0.004;
                blob.vx = Math.cos(blob.wanderAngle) * 0.85; blob.vy = Math.sin(blob.wanderAngle) * 0.85;
                blob.x += blob.vx; blob.y += blob.vy;
                if (blob.x > w + blob.size / 2) blob.x = -blob.size / 2;
                if (blob.x < -blob.size / 2) blob.x = w + blob.size / 2;
                if (blob.y > h + blob.size / 2) blob.y = -blob.size / 2;
                if (blob.y < -blob.size / 2) blob.y = h + blob.size / 2;
            }
            blob.el.style.transform = `translate3d(${blob.x - blob.size / 2}px, ${blob.y - blob.size / 2}px, 0)`;
        }
        state.ambientRaf = requestAnimationFrame(runAmbientPhysics);
    }

    function freezeAmbient() {
        if (state.ambientRaf) cancelAnimationFrame(state.ambientRaf);
        state.ambientRaf = 0;
        state.ambientBlobs.forEach(blob => {
            blob.el.style.willChange = 'auto';
        });
    }

    function resumeAmbient() {
        if (!state.ambient || !state.handoffActive || state.ambientRaf) return;
        state.ambientBlobs.forEach(blob => {
            blob.el.style.willChange = 'transform';
        });
        state.ambientRaf = requestAnimationFrame(runAmbientPhysics);
    }

    function finishHandoff(options = {}) {
        if (!state.handoffActive) return;
        state.handoffActive = false;
        document.body.classList.remove('doorpi-intro-handoff-active');
        clearHandoffAssets();

        revealMainSystemUI();
        try {
            const bgBlur = document.getElementById('bgBlur');
            const heroReady = !!(bgBlur?.src && bgBlur.style.opacity !== '0');
            if (heroReady) window._stopBlobBg?.();
            else window._startBlobBg?.();
        } catch { }

        if (state.ambientRaf) cancelAnimationFrame(state.ambientRaf);
        state.ambientRaf = 0;
        const layer = state.ambient;
        state.ambient = null; state.ambientBlobs = [];
        if (!layer) return;
        const requestedFade = Number(options.fadeMs ?? 900);
        const fadeMs = Number.isFinite(requestedFade) ? Math.max(0, Math.min(2000, requestedFade)) : 900;
        layer.style.transitionDuration = `${fadeMs}ms`;
        layer.classList.remove('is-active');
        layer.classList.add('is-ending');
        window.setTimeout(() => layer.remove(), fadeMs + 50);
    }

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
    window.DoorpiIntro = {
        start, runAfterIntro, finishHandoff, skip: skipIntro,
        isRunning: () => state.started && !state.completed,
        isComplete: () => state.finishDispatched,
        customPlaybackTime: () => state.config?.customVideo && !state.completed ? state.playbackTime : -1,
        isPrepared: () => state.prepared,
        isHandoffActive: () => state.handoffActive,
        startUserPickerAmbient: () => {
            state.pendingInitialDestination = 'user-picker';
            createNativeHandoffAmbient();
            if (state.skipRequested) requestAnimationFrame(skipIntro);
        },
        freezeUserPickerAmbient: freezeAmbient,
        resumeUserPickerAmbient: resumeAmbient,
        setVolume: postIntroVolume,
        getUserPickerClasses: () => {
            const cfg = state.handoffConfig || {};
            const userPicker = cfg.userPicker || {};
            const transparent = userPicker.transparentBackdrop ?? cfg.transparentBackdrop ?? true;
            return [
                transparent ? 'doorpi-intro-handoff' : '',
                ...classListFrom(userPicker.className || userPicker.class || cfg.userPickerClass)
            ].filter(Boolean);
        },
        getSetupClasses: () => {
            const cfg = state.handoffConfig || {};
            const setup = cfg.setup || {};
            const userPicker = cfg.userPicker || {};
            const transparent = setup.transparentBackdrop ?? userPicker.transparentBackdrop ?? cfg.transparentBackdrop ?? true;
            return [
                transparent ? 'doorpi-intro-handoff' : '',
                ...classListFrom(setup.className || setup.class || cfg.setupClass || userPicker.className || userPicker.class || cfg.userPickerClass)
            ].filter(Boolean);
        },
        prepareSetupHandoff: open => {
            state.pendingInitialDestination = 'setup';
            createNativeHandoffAmbient();
            if (typeof open === 'function') {
                state.pendingSetup = open;
                runAfterIntro(showPendingIntroSetup);
            }
            if (state.skipRequested) requestAnimationFrame(skipIntro);
            return true;
        },
        canSkip: () => state.started && !state.completed && isInitialUiReadyForSkip(),
        shouldDeferUserPicker: () => false
    };

    // INJEÇÃO ULTRA-RÁPIDA (Não espera o resto da página carregar)
    injectStyles();
    try {
        window.chrome?.webview?.addEventListener('message', handleHostMessage);
    } catch { }
    if (document.body) {
        start();
    } else {
        const observer = new MutationObserver(() => {
            if (document.body) {
                observer.disconnect();
                start();
            }
        });
        observer.observe(document.documentElement, { childList: true });

        // Fallback de segurança garantida
        document.addEventListener('DOMContentLoaded', () => {
            if (!state.started) {
                observer.disconnect();
                start();
            }
        });
    }
})();
