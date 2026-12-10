    let allInstalledApps = [];
    let cachedFolders = null;
    let supportedStores = [];
    let currentSourceFilter = ['all'];
    let isFolderOperationInProgress = false;
    window.newGameIdsThisSession = new Set();
    window.recentlyOpenedIds = [];
    window.isGlobalLoading = false;
    window._doorpiUsers = [];
    window._doorpiCurrentUserId = '';
    window._pendingExtensionUpdates = {};
    window.DoorpiDisplayMetrics = { dpiScale: 1 };

    window.setDoorpiSessionLocked = function (locked) {
        const shouldLock = locked === true;
        document.body.classList.toggle('doorpi-session-locked', shouldLock);
        if (shouldLock) {
            window.stopHomeFeatureTrailer?.({ resumeAudio: false });
        } else {
            window.ensureDoorpiHomeAmbient?.();
        }
    };

    window.DoorpiLayoutScale = (() => {
        const KEY = 'doorpi.layoutScale.v1';
        const MIN = 0.25;
        const MAX = 1.80;
        const DEFAULT = 1;
        let value = DEFAULT;

        function clamp(raw) {
            const n = Number(raw);
            if (!Number.isFinite(n)) return DEFAULT;
            return Math.max(MIN, Math.min(MAX, n));
        }

        function apply(raw, persistLocal = true) {
            value = clamp(raw);
            document.documentElement.style.setProperty('--doorpi-layout-scale', value.toFixed(2));
            if (persistLocal) {
                try { localStorage.setItem(KEY, value.toFixed(2)); } catch { }
            }
            window.dispatchEvent(new CustomEvent('doorpi:layout-scale-changed', { detail: { scale: value } }));
            return value;
        }

        function save(raw) {
            const next = apply(raw, true);
            if (typeof postToHost === 'function') {
                postToHost({ action: 'saveDisplaySettings', layoutScale: next });
            }
            return next;
        }

        function get() {
            return value;
        }

        function reset() {
            return save(DEFAULT);
        }

        try {
            const saved = localStorage.getItem(KEY);
            if (saved) value = clamp(saved);
        } catch { }
        apply(value, false);

        return { min: MIN, max: MAX, defaultValue: DEFAULT, apply, save, get, reset };
    })();

    document.addEventListener('contextmenu', event => event.preventDefault(), true);
    document.addEventListener('keydown', event => {
        const key = (event.key || '').toLowerCase();
        const blocked =
            event.key === 'F12' ||
            (event.ctrlKey && event.shiftKey && ['i', 'j', 'c'].includes(key)) ||
            (event.ctrlKey && key === 'u');
        if (!blocked) return;
        event.preventDefault();
        event.stopPropagation();
    }, true);

    const DOORPI_BULK_LIBRARY_THRESHOLD = 3;
    let _pendingNewGameQueue = [];
    let _pendingNewGameTimer = 0;
    let _pendingRenderGamesPayload = null;
    let _pendingRenderGamesTimer = 0;
    const FIRST_RUN_TUTORIAL_PENDING_KEY = 'doorpi.firstRunTutorial.pending.v1';
    const FIRST_RUN_TUTORIAL_DONE_KEY = 'doorpi.firstRunTutorial.done.v1';

    window.DoorpiFirstRunTutorial = (() => {
        let page = 0;

        function storageGet(key) {
            try { return localStorage.getItem(key); }
            catch { return null; }
        }

        function storageSet(key, value) {
            try { localStorage.setItem(key, value); }
            catch { }
        }

        function storageRemove(key) {
            try { localStorage.removeItem(key); }
            catch { }
        }

        function shouldShow() {
            return storageGet(FIRST_RUN_TUTORIAL_PENDING_KEY) === 'true' &&
                storageGet(FIRST_RUN_TUTORIAL_DONE_KEY) !== 'true';
        }

        function ensureStyles() {
            if (document.getElementById('doorpiFirstRunTutorialStyles')) return;
            const s = document.createElement('style');
            s.id = 'doorpiFirstRunTutorialStyles';
            s.textContent = `
                .doorpi-first-run-tutorial {
                    position: fixed;
                    inset: 0;
                    z-index: 18500;
                    display: none;
                    align-items: center;
                    justify-content: center;
                    padding: clamp(28px, 6vw, 92px);
                    background: radial-gradient(circle at 50% 45%, rgba(32,52,92,.26), transparent 42%), rgba(0,0,8,.74);
                    backdrop-filter: blur(14px) brightness(.72);
                    -webkit-backdrop-filter: blur(14px) brightness(.72);
                    color: #fff;
                    text-align: center;
                }
                .doorpi-first-run-tutorial.visible { display: flex; }
                .first-run-panel {
                    width: min(920px, 90vw);
                    display: grid;
                    gap: clamp(16px, 2.1vh, 30px);
                    animation: firstRunIn .36s cubic-bezier(.2,.9,.2,1) both;
                }
                @keyframes firstRunIn {
                    from { opacity: 0; transform: translateY(18px) scale(.985); }
                    to { opacity: 1; transform: none; }
                }
                .first-run-title {
                    margin: 0;
                    font-size: clamp(1.8rem, 3.8vw, 4.8rem);
                    line-height: .95;
                    font-weight: 300;
                    letter-spacing: -.035em;
                    text-shadow: 0 0 42px rgba(125,203,255,.22), 0 18px 80px rgba(0,0,0,.72);
                }
                .first-run-copy {
                    display: grid;
                    gap: clamp(10px, 1.35vh, 17px);
                    margin: 0 auto;
                    max-width: 780px;
                    color: rgba(255,255,255,.82);
                    font-size: clamp(1rem, 1.28vw, 1.58rem);
                    line-height: 1.34;
                    font-weight: 340;
                }
                .first-run-copy p {
                    margin: 0;
                }
                .first-run-action {
                    justify-self: center;
                    min-width: clamp(170px, 14vw, 260px);
                    min-height: clamp(46px, 5vh, 62px);
                    border: 1px solid rgba(255,255,255,.18);
                    border-radius: 10px;
                    background: rgba(255,255,255,.88);
                    color: #050711;
                    font: inherit;
                    font-size: clamp(.9rem, 1.02vw, 1.18rem);
                    font-weight: 760;
                    letter-spacing: .02em;
                    outline: none;
                    cursor: pointer;
                    box-shadow: 0 20px 60px rgba(0,0,0,.42), 0 0 34px rgba(125,203,255,.16);
                    transition: transform .16s ease, box-shadow .16s ease, background .16s ease;
                }
                .first-run-action:focus,
                .first-run-action:hover {
                    transform: translateY(-2px) scale(1.03);
                    background: #fff;
                    box-shadow: 0 24px 70px rgba(0,0,0,.52), 0 0 0 5px rgba(255,255,255,.16), 0 0 44px rgba(125,203,255,.26);
                }
                .first-run-hint {
                    color: rgba(255,255,255,.48);
                    font-size: clamp(.84rem, 1vw, 1.12rem);
                    letter-spacing: .12em;
                    text-transform: uppercase;
                }
                .doorpi-shortcut-combo {
                    display: inline-flex;
                    align-items: center;
                    justify-content: center;
                    gap: .34em;
                    white-space: nowrap;
                    vertical-align: middle;
                    transform: translateY(-.04em);
                }
                .doorpi-shortcut-plus {
                    color: rgba(255,255,255,.42);
                    font-size: .72em;
                    font-weight: 760;
                }
                .doorpi-keycap {
                    min-width: 2.45em;
                    height: 1.62em;
                    padding: 0 .62em;
                    border-radius: .5em;
                    display: inline-flex;
                    align-items: center;
                    justify-content: center;
                    background: linear-gradient(180deg, rgba(255,255,255,.18), rgba(255,255,255,.055));
                    border: 1px solid rgba(255,255,255,.30);
                    box-shadow: inset 0 1px 0 rgba(255,255,255,.20), 0 .32em .9em rgba(0,0,0,.30);
                    color: rgba(255,255,255,.94);
                    font-size: .58em;
                    font-weight: 860;
                    letter-spacing: .08em;
                }
                .doorpi-xbox-logo-btn {
                    width: 2.08em;
                    height: 2.08em;
                    border-radius: 50%;
                    display: inline-flex;
                    align-items: center;
                    justify-content: center;
                    background: linear-gradient(180deg, #f6f6f7, #c9ccd2);
                    border: 1px solid rgba(255,255,255,.48);
                    box-shadow: inset 0 .12em .22em rgba(255,255,255,.58), inset 0 -.18em .34em rgba(0,0,0,.22), 0 .34em .82em rgba(0,0,0,.34);
                    color: #151820;
                }
                .doorpi-xbox-logo-btn svg {
                    width: 1.18em;
                    height: 1.18em;
                    display: block;
                    fill: currentColor;
                }
                .doorpi-face-x {
                    width: 1.45em;
                    height: 1.45em;
                    border-radius: 50%;
                    display: inline-flex;
                    align-items: center;
                    justify-content: center;
                    background: #003e92;
                    color: #fff;
                    font-size: .72em;
                    font-weight: 900;
                    line-height: 1;
                    box-shadow: inset 0 1px 0 rgba(255,255,255,.22), 0 .24em .6em rgba(0,0,0,.28);
                    vertical-align: middle;
                    transform: translateY(-.07em);
                }
                .first-run-em {
                    color: rgba(255,255,255,.96);
                    font-weight: 620;
                    text-shadow: 0 0 26px rgba(125,203,255,.20);
                }
                .doorpi-stickcap {
                    width: 2.08em;
                    height: 2.08em;
                    border-radius: 50%;
                    position: relative;
                    display: inline-flex;
                    align-items: center;
                    justify-content: center;
                    background:
                        radial-gradient(circle at 38% 30%, rgba(255,255,255,.26), transparent 18%),
                        radial-gradient(circle at 50% 55%, rgba(255,255,255,.08), transparent 46%),
                        linear-gradient(180deg, #303340, #11131b);
                    border: 1px solid rgba(255,255,255,.22);
                    box-shadow: inset 0 .18em .32em rgba(255,255,255,.08), inset 0 -.24em .42em rgba(0,0,0,.42), 0 .38em .9em rgba(0,0,0,.36);
                    color: rgba(255,255,255,.95);
                    font-size: .58em;
                    font-weight: 900;
                    letter-spacing: .04em;
                }
                .doorpi-stickcap::after {
                    content: '';
                    position: absolute;
                    inset: 28%;
                    border-radius: 50%;
                    border: 1px solid rgba(255,255,255,.28);
                    box-shadow: 0 0 0 .18em rgba(0,0,0,.14);
                }
            `;
            document.head.appendChild(s);
        }

        function xboxLogoSvg() {
            return `<svg viewBox="1 1 30 30" xmlns="http://www.w3.org/2000/svg" aria-hidden="true"><path d="M11.9 9.3c-5.1-5.1-6.4-4-6.4-4C2.7 8 1 11.8 1 16c0 3.4 1.1 6.6 3.1 9.1h.1V25C3 21.5 8.9 12.9 11.9 9.3zm14.6-4s-1.3-1.1-6.4 3.9c3 3.6 8.9 12.2 7.7 15.7v.1h.1c1.9-2.5 3.1-5.7 3.1-9.1 0-4.1-1.7-7.9-4.5-10.6zM16 5.4c.5-.2 4.9-2.8 7.8-2.1h.1v-.1C21.5 1.8 19 1 16 1s-5.5.8-7.8 2.2v.1h.1c2.5-.6 6.6 1.5 7.7 2.1zm0 7.7c0-.1 0-.1 0 0C11.4 16.5 3.7 25 6.1 27.3 8.8 29.6 12.2 31 16 31s7.2-1.4 9.9-3.7c2.3-2.4-5.4-10.8-9.9-14.2z"/></svg>`;
        }

        function shortcutHtml() {
            return `<span class="doorpi-shortcut-combo" aria-label="Xbox ou LB + RB + R3">
                <span class="doorpi-xbox-logo-btn">${xboxLogoSvg()}</span>
                <span class="doorpi-shortcut-plus">/</span>
                <span class="doorpi-keycap">LB</span>
                <span class="doorpi-shortcut-plus">+</span>
                <span class="doorpi-keycap">RB</span>
                <span class="doorpi-shortcut-plus">+</span>
                <span class="doorpi-stickcap">R3</span>
            </span>`;
        }

        function closeButtonHtml() {
            return `<span class="doorpi-face-x">X</span>`;
        }

        function formatTutorialText(text) {
            return escapeHtml(text)
                .replaceAll('__DOORPI_RETURN_SHORTCUT__', shortcutHtml())
                .replaceAll('__DOORPI_CLOSE_BUTTON__', closeButtonHtml())
                .replace(/\b(YouTube|Discord|GitHub|Doorpi|multitarefas|beta)\b/g, '<span class="first-run-em">$1</span>');
        }

        function pages() {
            const shortcutToken = '__DOORPI_RETURN_SHORTCUT__';
            const closeToken = '__DOORPI_CLOSE_BUTTON__';
            return [
                [
                    typeof t === 'function' ? t('firstRunPage1', shortcutToken, closeToken) : `Para sair de qualquer jogo ou aplicativo, pressione ${shortcutToken} a qualquer momento para retornar ao Doorpi. Você pode fechar qualquer aplicativo pelas opções pressionando ${closeToken}.`
                ],
                [
                    typeof t === 'function' ? t('firstRunPage2a') : 'O Doorpi permite multitarefas, você é livre para ouvir YouTube, usar Discord e jogar tudo ao mesmo tempo!',
                    typeof t === 'function' ? t('firstRunPage2b', shortcutToken) : `Pressione ${shortcutToken} para minimizar e abrir outra aplicação quando quiser.`,
                    typeof t === 'function' ? t('firstRunPage2c') : 'Esta é uma versão beta. Caso encontre algum problema, reporte no GitHub do projeto.',
                    typeof t === 'function' ? t('firstRunPage2d') : 'Divirta-se!'
                ]
            ];
        }

        function render() {
            const overlay = document.getElementById('doorpiFirstRunTutorial');
            if (!overlay) return;
            const tr = (key, ...args) => typeof t === 'function' ? t(key, ...args) : key;
            const allPages = pages();
            const copy = allPages[Math.min(page, allPages.length - 1)] || [];
            const isLast = page >= allPages.length - 1;
            overlay.innerHTML = `
                <section class="first-run-panel" aria-live="polite">
                    <h1 class="first-run-title">${tr('firstRunTitle')}</h1>
                    <div class="first-run-copy">
                        ${copy.map(text => `<p>${formatTutorialText(text)}</p>`).join('')}
                    </div>
                    <button class="first-run-action" type="button" tabindex="0">
                        ${isLast ? tr('firstRunFinish') : tr('firstRunNext')}
                    </button>
                    <div class="first-run-hint">${tr('firstRunHint')}</div>
                </section>
            `;
            overlay.querySelector('.first-run-action')?.addEventListener('click', confirm);
            requestAnimationFrame(() => overlay.querySelector('.first-run-action')?.focus());
        }

        function show() {
            if (!shouldShow()) return false;
            if (window._userSwitching || window.isDoorpiSessionTransitionActive?.()) {
                window._doorpiFirstRunTutorialDeferred = true;
                return false;
            }
            if (isOpen()) return true;
            ensureStyles();
            let overlay = document.getElementById('doorpiFirstRunTutorial');
            if (!overlay) {
                overlay = document.createElement('div');
                overlay.id = 'doorpiFirstRunTutorial';
                overlay.className = 'doorpi-first-run-tutorial doorpi-manager-overlay';
                overlay.dataset.required = 'true';
                document.body.appendChild(overlay);
            }
            page = 0;
            render();
            overlay.classList.add('visible');
            overlay.style.display = 'flex';
            window.updateDoorpiQuickMenuAvailability?.();
            return true;
        }

        function finish() {
            const overlay = document.getElementById('doorpiFirstRunTutorial');
            window.quarantineDoorpiGamepadActions?.(500);
            window._doorpiSuppressPointer?.(320);
            storageSet(FIRST_RUN_TUTORIAL_DONE_KEY, 'true');
            storageRemove(FIRST_RUN_TUTORIAL_PENDING_KEY);
            if (overlay) {
                overlay.classList.remove('visible');
                overlay.style.display = 'none';
            }
            window.updateDoorpiQuickMenuAvailability?.();
            requestAnimationFrame(async () => {
                await _waitForDoorpiInteractiveReady({ mode: 'first-run-tutorial-finished' });
                scheduleDoorpiFocusRecovery?.();
            });
            return true;
        }

        function confirm() {
            if (!isOpen()) return false;
            const allPages = pages();
            if (page < allPages.length - 1) {
                page += 1;
                render();
                return true;
            }
            return finish();
        }

        function isOpen() {
            const overlay = document.getElementById('doorpiFirstRunTutorial');
            return !!(overlay && overlay.style.display !== 'none' && overlay.classList.contains('visible'));
        }

        return { maybeShow: show, confirm, isOpen };
    })();

    function _libraryUpdateShouldWait() {
        const phase = window._navMenuPhase || 'closed';
        const allowSessionRender = window._doorpiAllowLibraryRenderDuringSessionTransition === true;
        return phase === 'opening'
            || phase === 'closing'
            || document.body.classList.contains('nav-menu-closing')
            || (!allowSessionRender && window._userSwitching === true)
            || (!allowSessionRender && window.isDoorpiSessionTransitionActive?.() === true);
    }

    function _enqueueNewGameForLibrary(channel, data) {
        _pendingNewGameQueue.push({ channel, data: { ...data } });
        if (_pendingNewGameTimer) clearTimeout(_pendingNewGameTimer);
        _pendingNewGameTimer = setTimeout(_flushNewGameQueue, 110);
    }

    function _flushNewGameQueue() {
        _pendingNewGameTimer = 0;
        if (_pendingNewGameQueue.length === 0) return;

        if (_libraryUpdateShouldWait()) {
            _pendingNewGameTimer = setTimeout(_flushNewGameQueue, 80);
            return;
        }

        const batch = _pendingNewGameQueue.splice(0);
        const byChannel = new Map();
        batch.forEach(entry => {
            if (!byChannel.has(entry.channel)) byChannel.set(entry.channel, []);
            byChannel.get(entry.channel).push(entry.data);
        });

        requestAnimationFrame(() => {
            byChannel.forEach((items, channel) => {
                const silent = items.length > DOORPI_BULK_LIBRARY_THRESHOLD;
                if (silent && typeof window.clearLoadingCards === 'function') {
                    window.clearLoadingCards(channel === 'media' ? 'media' : 'games');
                }
                if (silent && window.AppStore?.mutations?.addItems) {
                    window.AppStore.mutations.addItems(channel, items, { silent: true });
                } else {
                    items.forEach(item => window.AppStore?.mutations?.addItem(channel, item, { silent: false }));
                }
            });
        });
    }

    function _countSessionNewGames(items) {
        if (!Array.isArray(items)) return 0;
        return items.reduce((count, item) => {
            const ids = [item.id, item.Id, item.launchUrl, item.LaunchUrl, item.path, item.Path].filter(Boolean);
            const isNew = ids.some(id => window.newGameIdsThisSession?.has(id)
                || window.newGameIdsThisSession?.has(String(id).replace(/\/$/, '')));
            return count + (isNew ? 1 : 0);
        }, 0);
    }

    // A cleared grid contains Add, but is not proof that the host's library arrived.
    // Track the actual batch through the store and the grid's deferred DOM commit.
    let _doorpiGamesPresentation = null;
    window.getDoorpiGamesPresentation = () => _doorpiGamesPresentation;
    window.resetDoorpiGamesPresentation = () => {
        _doorpiGamesPresentation = null;
        _pendingRenderGamesPayload = null;
        clearTimeout(_pendingRenderGamesTimer);
        _pendingRenderGamesTimer = 0;
    };

    function _scheduleRenderGamesBatch(payload) {
        const presentation = {
            profileId: String(window._doorpiCurrentUserId || ''),
            count: (payload.games || []).length,
            committed: false
        };
        _doorpiGamesPresentation = presentation;
        const valid = () => _doorpiGamesPresentation === presentation &&
            presentation.profileId === String(window._doorpiCurrentUserId || '');
        payload = { ...payload, presentation, valid };
        _pendingRenderGamesPayload = payload;
        if (_pendingRenderGamesTimer) clearTimeout(_pendingRenderGamesTimer);

        const flush = () => {
            _pendingRenderGamesTimer = 0;
            if (!_pendingRenderGamesPayload) return;

            if (_libraryUpdateShouldWait()) {
                _pendingRenderGamesTimer = setTimeout(flush, 80);
                return;
            }

            const current = _pendingRenderGamesPayload;
            _pendingRenderGamesPayload = null;

            requestAnimationFrame(() => {
                if (!current.valid()) return;
                if (!window.AppStore?.mutations?.setBatch) return;
                if (current.silent && typeof window.clearLoadingCards === 'function') {
                    window.clearLoadingCards('games');
                }

                window.AppStore.mutations.setBatch('games', current.games || [], {
                    silent: !!current.silent,
                    onRendered: () => {
                        if (current.valid()) current.presentation.committed = true;
                    }
                });
                window._navMenuDataChanged?.('games');

                if (current.wasOnMedia && current.heroSnapSrc && !current.silent) {
                    requestAnimationFrame(() => {
                        if (current.valid()) switchHeroBackground(current.heroSnapSrc, current.heroSnapLogo, current.heroSnapHoriz);
                    });
                }
            });
        };

        _pendingRenderGamesTimer = setTimeout(flush, _libraryUpdateShouldWait() ? 80 : 0);
    }


    // Stream the soundscape. Only the short overlap at the loop boundary needs two voices.
    class SeamlessPlayer {
        constructor(maxVolume) {
            this.maxVolume = maxVolume;
            this.volume = maxVolume;
            this.crossfade = 0.12;
            this.requested = false;
            this.current = null;
            this.voices = [];
        }

        context() {
            return this.ctx ??= new (window.AudioContext || window.webkitAudioContext)();
        }

        createVoice(file) {
            const ctx = this.context();
            const media = new Audio();
            media.preload = 'metadata';
            media.src = './' + file;
            const gain = ctx.createGain();
            ctx.createMediaElementSource(media).connect(gain);
            gain.connect(this.master);
            const voice = { media, gain, file };
            const schedule = () => this.scheduleBoundary(voice);
            media.addEventListener('playing', schedule);
            media.addEventListener('durationchange', schedule);
            media.addEventListener('ended', () => this.advance(voice));
            this.voices.push(voice);
            return voice;
        }

        ramp(gain, target, seconds) {
            const now = this.ctx.currentTime;
            gain.cancelAndHoldAtTime(now);
            gain.linearRampToValueAtTime(target, now + seconds);
        }

        scheduleBoundary(voice) {
            if (voice !== this.current || !this.requested || voice.media.paused) return;
            clearTimeout(this.boundaryTimer);
            if (voice.file === 'wake.wav' || !Number.isFinite(voice.media.duration)) return;
            const remaining = voice.media.duration - voice.media.currentTime;
            this.boundaryTimer = setTimeout(() => {
                if (voice.media.duration - voice.media.currentTime > this.crossfade + 0.02)
                    this.scheduleBoundary(voice);
                else this.advance(voice);
            }, Math.max(0, remaining - this.crossfade) * 1000);
        }

        advance(previous) {
            if (previous !== this.current || !this.requested || !this.volume) return;
            let next = this.voices.find(v => v.file === 'ambience.wav' && v !== previous);
            next ??= this.createVoice('ambience.wav');
            this.current = next;
            next.media.currentTime = 0;
            const overlap = !previous.media.ended && previous.file === 'ambience.wav';
            const now = this.ctx.currentTime;
            next.gain.gain.cancelScheduledValues(now);
            next.gain.gain.setValueAtTime(overlap ? 0 : 1, now);
            if (overlap) {
                this.ramp(next.gain.gain, 1, this.crossfade);
                this.ramp(previous.gain.gain, 0, this.crossfade);
            }
            this.startVoice(next);
        }

        startVoice(voice) {
            voice.media.play().catch(error => {
                if (error.name !== 'AbortError') console.warn('Falha na reprodução do ambiente', error);
            });
        }

        play() {
            this.requested = true;
            clearTimeout(this.pauseTimer);
            if (!this.volume) return;
            const ctx = this.context();
            if (!this.master) {
                this.master = ctx.createGain();
                this.master.gain.value = 0;
                this.master.connect(ctx.destination);
                this.current = this.createVoice('wake.wav');
            }
            if (ctx.state === 'suspended') ctx.resume().catch(() => {});
            this.ramp(this.master.gain, this.volume, 1.2);
            if (this.current.media.ended) this.advance(this.current);
            else if (this.current.media.paused) this.startVoice(this.current);
            else this.scheduleBoundary(this.current);
        }

        restartFromBeginning() {
            clearTimeout(this.boundaryTimer);
            for (const { media } of this.voices) { media.pause(); media.currentTime = 0; }
            this.current = this.voices[0] ?? null;
            this.play();
        }

        pause(durationMs = 800) {
            this.requested = false;
            this.fadeOut(durationMs);
        }

        fadeOut(durationMs) {
            clearTimeout(this.boundaryTimer);
            clearTimeout(this.pauseTimer);
            if (!this.master) return;
            this.ramp(this.master.gain, 0, durationMs / 1000);
            this.pauseTimer = setTimeout(() => {
                for (const { media } of this.voices) media.pause();
                this.ctx.suspend().catch(() => {});
            }, durationMs + 30);
        }

        setVolumeScale(scale) {
            const old = this.volume;
            this.volume = this.maxVolume * Math.max(0, Math.min(1, Number(scale) || 0));
            if (!this.requested || old === this.volume) return;
            if (!this.volume) this.fadeOut(120);
            else if (!old) this.play();
            else if (this.master) this.ramp(this.master.gain, this.volume, 0.12);
        }
    }

    const MAX_AMBIENCE_VOLUME = 0.4;
    window._audioPlayer = new SeamlessPlayer(MAX_AMBIENCE_VOLUME);

    window._isIntroComplete = false;
    window._doorpiOfficialReturnSuppressUntil = 0;
    window._isDoorpiFocused = document.hasFocus(); // Lê o estado inicial

    // ── SISTEMA DE DISPARO POR ESTADO ───────────────────────────────────
    window._isExternalAppRunning = false; // Flag global de estado do App

    window._startSystemAudio = function (force = false) {
        if (!window._isIntroComplete) return;
        if (window._isExternalAppRunning) return; // Impede que toque se o app estiver aberto em 2º plano
        if (window._isDoorpiFocused || force) {
            window._audioPlayer.play();
        }
    };

    window._stopSystemAudio = function () {
        window._audioPlayer.pause(800);
    };

    window._pauseAmbience = window._stopSystemAudio;

    window._restartSystemAudioForNewSession = function () {
        if (!window._isIntroComplete) return;
        window._isExternalAppRunning = false;
        window._isDoorpiFocused = true;
        window._audioPlayer.restartFromBeginning();
    };

    window._setDoorpiHomeInteractionBlocked = function (blocked = false) {
        const roots = [
            document.querySelector('.main-content-wrapper'),
            document.querySelector('.doorpi-top-cluster'),
            document.getElementById('doorpiNotificationCenter')
        ].filter(Boolean);

        roots.forEach(root => {
            try { root.inert = !!blocked; } catch { }
            if (blocked) {
                root.setAttribute('aria-hidden', 'true');
                root.style.pointerEvents = 'none';
            } else {
                root.removeAttribute('aria-hidden');
                root.style.pointerEvents = '';
                try { root.inert = false; } catch { }
            }
        });
    };

    window.isDoorpiSessionTransitionActive = function () {
        if (window.isDoorpiHomeEntryRecoveryOpen?.()) return false;
        const overlay = document.getElementById('doorpiUserSwitchLogout');
        const overlayActive = !!overlay &&
            overlay.style.display !== 'none' &&
            overlay.style.pointerEvents !== 'none' &&
            overlay.classList.contains('visible');
        return !!window._userSwitching || overlayActive;
    };

    document.addEventListener('keydown', (e) => {
        if (!window.isDoorpiSessionTransitionActive?.()) return;
        e.preventDefault();
        e.stopImmediatePropagation();
    }, true);

    document.addEventListener('click', (e) => {
        if (!window.isDoorpiSessionTransitionActive?.()) return;
        e.preventDefault();
        e.stopImmediatePropagation();
    }, true);

    window._doorpiNativeDialogSuppressUntil = 0;
    window._doorpiSuppressNativeDialogPointer = function (durationMs = 900) {
        window._doorpiNativeDialogSuppressUntil = Date.now() + durationMs;
    };
    window._doorpiPointerSuppressUntil = 0;
    window._doorpiSuppressPointer = function (durationMs = 280) {
        window._doorpiPointerSuppressUntil = Date.now() + durationMs;
    };
    ['pointerdown', 'pointerup', 'mousedown', 'mouseup', 'click', 'dblclick'].forEach(type => {
        document.addEventListener(type, (e) => {
            const now = Date.now();
            if (now >= (window._doorpiNativeDialogSuppressUntil || 0) &&
                now >= (window._doorpiPointerSuppressUntil || 0)) {
                return;
            }
            e.preventDefault();
            e.stopImmediatePropagation();
        }, true);
    });

    document.addEventListener('pointerdown', (e) => {
        if (!window.isDoorpiSessionTransitionActive?.()) return;
        e.preventDefault();
        e.stopImmediatePropagation();
    }, true);

    window.DoorpiUiSound = (() => {
        // Ajustes centrais dos sons de UI.
        const uiSound = {
            masterGain: 0.65,
            space: {
                delay: 0.055,
                feedback: 0.10,
                lowpass: 2200,
                wet: 0.09,
            },
            move: {
                gain: 0.18,
                frequency: 300,
                endFrequency: 520,
                attack: 0.012,
            },
            confirm: {
                gain: 0.19,
                frequency: 330,
                endFrequency: 610,
                attack: 0.016,
            },
            back: {
                gain: 0.095,
                frequency: 320,
                endFrequency: 200,
                attack: 0.03,
                space: 0.16,
            },
        };

        let masterGain = null;
        let spaceInput = null;
        let spaceContext = null;
        let lastMoveAt = 0;
        let noiseBuffer = null;
        const baseGains = {
            navigation: uiSound.move.gain,
            confirm: uiSound.confirm.gain,
            back: uiSound.back.gain
        };
        const volumeScales = {
            navigation: 1,
            confirm: 1,
            back: 1
        };

        window.DoorpiUiSoundConfig = uiSound;

        function ctx() {
            return window._audioPlayer?.context() || null;
        }

        function ensureMaster(context) {
            if (!masterGain) {
                masterGain = context.createGain();
                masterGain.gain.value = uiSound.masterGain;
                masterGain.connect(context.destination);
            }
            return masterGain;
        }

        function ensureSpace(context) {
            if (spaceInput && spaceContext === context) return spaceInput;

            spaceContext = context;
            spaceInput = context.createGain();
            const delay = context.createDelay(0.25);
            const feedback = context.createGain();
            const filter = context.createBiquadFilter();
            const wet = context.createGain();

            delay.delayTime.value = uiSound.space.delay;
            feedback.gain.value = uiSound.space.feedback;
            filter.type = 'lowpass';
            filter.frequency.value = uiSound.space.lowpass;
            filter.Q.value = 0.45;
            wet.gain.value = uiSound.space.wet;

            spaceInput.connect(delay);
            delay.connect(filter);
            filter.connect(wet);
            filter.connect(feedback);
            feedback.connect(delay);
            wet.connect(ensureMaster(context));

            return spaceInput;
        }

        function getNoiseBuffer(context) {
            if (noiseBuffer && noiseBuffer.sampleRate === context.sampleRate) return noiseBuffer;

            const length = Math.max(1, Math.floor(context.sampleRate * 0.18));
            noiseBuffer = context.createBuffer(1, length, context.sampleRate);
            const data = noiseBuffer.getChannelData(0);
            for (let i = 0; i < length; i++) {
                data[i] = (Math.random() * 2 - 1) * 0.28;
            }
            return noiseBuffer;
        }

        function playTone(context, at, frequency, duration, gainValue, options = {}) {
            const osc = context.createOscillator();
            const gain = context.createGain();
            const endFrequency = options.endFrequency ?? frequency;
            const attack = options.attack ?? 0.012;
            const type = options.type ?? 'sine';

            osc.type = type;
            osc.frequency.setValueAtTime(frequency, at);
            if (endFrequency !== frequency) {
                osc.frequency.exponentialRampToValueAtTime(Math.max(1, endFrequency), at + duration);
            }
            gain.gain.setValueAtTime(0.0001, at);
            gain.gain.exponentialRampToValueAtTime(gainValue, at + attack);
            gain.gain.exponentialRampToValueAtTime(0.0001, at + duration);

            osc.connect(gain);
            gain.connect(ensureMaster(context));
            let send = null;
            if (options.space) {
                send = context.createGain();
                send.gain.value = options.space;
                gain.connect(send);
                send.connect(ensureSpace(context));
            }
            osc.start(at);
            osc.stop(at + duration + 0.05);
            osc.onended = () => {
                try { osc.disconnect(); } catch { }
                try { gain.disconnect(); } catch { }
                try { send?.disconnect(); } catch { }
            };
        }

        function playNoise(context, at, duration, gainValue, options = {}) {
            const source = context.createBufferSource();
            const filter = context.createBiquadFilter();
            const gain = context.createGain();
            const attack = options.attack ?? 0.004;

            source.buffer = getNoiseBuffer(context);
            filter.type = options.filterType ?? 'highpass';
            filter.frequency.setValueAtTime(options.frequency ?? 2600, at);
            filter.Q.value = options.q ?? 0.7;

            gain.gain.setValueAtTime(0.0001, at);
            gain.gain.exponentialRampToValueAtTime(gainValue, at + attack);
            gain.gain.exponentialRampToValueAtTime(0.0001, at + duration);

            source.connect(filter);
            filter.connect(gain);
            gain.connect(ensureMaster(context));
            let send = null;
            if (options.space) {
                send = context.createGain();
                send.gain.value = options.space;
                gain.connect(send);
                send.connect(ensureSpace(context));
            }
            source.start(at);
            source.stop(at + duration + 0.05);
            source.onended = () => {
                try { source.disconnect(); } catch { }
                try { filter.disconnect(); } catch { }
                try { gain.disconnect(); } catch { }
                try { send?.disconnect(); } catch { }
            };
        }

        function gainFor(kind) {
            if (kind === 'confirm') return baseGains.confirm * volumeScales.confirm;
            if (kind === 'back') return baseGains.back * volumeScales.back;
            return baseGains.navigation * volumeScales.navigation;
        }

        function setVolumeScales(scales = {}) {
            ['navigation', 'confirm', 'back'].forEach(key => {
                if (scales[key] === undefined) return;
                const safe = Math.max(0, Math.min(1, Number(scales[key]) || 0));
                volumeScales[key] = safe;
            });
        }

        async function play(kind) {
            if (!window._isIntroComplete || window._isExternalAppRunning) return;
            const context = ctx();
            if (!context) return;

            if (kind === 'move') {
                const nowMs = performance.now();
                if (nowMs - lastMoveAt < 45) return;
                lastMoveAt = nowMs;
            }

            if (context.state === 'suspended') {
                try { await context.resume(); } catch { return; }
            }

            const now = context.currentTime;
            if (kind === 'confirm') {
                playTone(context, now + 0.002, uiSound.confirm.frequency, 0.16, gainFor('confirm'), {
                    endFrequency: uiSound.confirm.endFrequency,
                    attack: uiSound.confirm.attack,
                });
            } else if (kind === 'back') {
                playTone(context, now + 0.002, uiSound.back.frequency, 0.34, gainFor('back'), {
                    endFrequency: uiSound.back.endFrequency,
                    attack: uiSound.back.attack,
                    space: uiSound.back.space,
                });
            } else {
                playTone(context, now + 0.002, uiSound.move.frequency, 0.09, gainFor('navigation'), {
                    endFrequency: uiSound.move.endFrequency,
                    attack: uiSound.move.attack,
                });
            }
        }

        return { play, setVolumeScales };
    })();

    window.DoorpiSoundSettings = (() => {
        const storageKey = 'doorpi.sound.volumes.v1';
        const defaults = {
            ambience: 100,
            navigation: 100,
            confirm: 100,
            back: 100,
            intro: 100,
            trailer: 34
        };

        function clamp(value) {
            const n = Number(value);
            if (!Number.isFinite(n)) return 100;
            return Math.max(0, Math.min(100, Math.round(n)));
        }

        function readVolumes() {
            try {
                const raw = JSON.parse(localStorage.getItem(storageKey) || '{}');
                return Object.fromEntries(Object.keys(defaults).map(key => [key, clamp(raw[key] ?? defaults[key])]));
            } catch {
                return { ...defaults };
            }
        }

        function saveVolumes(volumes) {
            try { localStorage.setItem(storageKey, JSON.stringify(volumes)); } catch { }
        }

        function apply(volumes = readVolumes()) {
            window._audioPlayer?.setVolumeScale?.(volumes.ambience / 100);
            window.DoorpiUiSound?.setVolumeScales?.({
                navigation: volumes.navigation / 100,
                confirm: volumes.confirm / 100,
                back: volumes.back / 100
            });
            window.DoorpiIntro?.setVolume?.(volumes.intro / 100);
            window.setHomeTrailerVolume?.(volumes.trailer);
        }

        function setInternalVolume(key, value) {
            if (!Object.prototype.hasOwnProperty.call(defaults, key)) return readVolumes();
            const volumes = readVolumes();
            volumes[key] = clamp(value);
            saveVolumes(volumes);
            apply(volumes);
            return volumes;
        }

        const api = {
            getInternalVolumes: readVolumes,
            setInternalVolume,
            applyInternalVolumes: () => apply(readVolumes())
        };

        requestAnimationFrame(() => api.applyInternalVolumes());
        return api;
    })();

    function _readDoorpiAudioMuteFlag(data, fallback = false) {
        if (!data) return !!fallback;
        if (data.shouldMuteDoorpiAudio !== undefined) return !!data.shouldMuteDoorpiAudio;
        if (data.hasLiveExternalSession !== undefined) return !!data.hasLiveExternalSession;
        if (data.hasPendingSession !== undefined) return !!data.hasPendingSession;
        if (data.hasBlockingSession !== undefined) return !!data.hasBlockingSession;
        if (data.appAlive !== undefined) return !!data.appAlive;
        return !!fallback;
    }

    window._syncSystemAudioFromRuntime = function (shouldMuteDoorpiAudio) {
        window._isExternalAppRunning = !!shouldMuteDoorpiAudio;
        if (!window._isDoorpiFocused) return;

        if (window._isExternalAppRunning) {
            window._stopSystemAudio();
        } else {
            window._startSystemAudio(true);
        }
    };

    // ── GATILHOS DE RETORNO DO ÁUDIO (Navegador) ────────────────────────
        document.addEventListener('keydown', (e) => {
        if (e.repeat && ['Enter', 'Escape', 'Backspace'].includes(e.key)) return;
        if (e.altKey || e.ctrlKey || e.metaKey) return;
        if (window.isGlobalLoading) return;

        if (['ArrowUp', 'ArrowDown', 'ArrowLeft', 'ArrowRight'].includes(e.key)) {
            if (window.DoorpiControls?.isOpen?.()) return;
            window.DoorpiUiSound?.play('move');
        } else if (e.key === 'Enter') {
            window.DoorpiUiSound?.play('confirm');
        }
    }, true);

    window.addEventListener('focus', () => {
        window._isDoorpiFocused = true;
        window._startSystemAudio();

        const launchOverlay = document.getElementById('gameLaunchOverlay');
        if (launchOverlay && launchOverlay.classList.contains('visible') && launchOverlay.classList.contains('state-loading')) {
            const btn = document.getElementById('overlayCancelLaunchBtn');
            if (btn && btn.style.display !== 'none') {
                btn.focus();
            }
        }
    });

    window.addEventListener('blur', () => {
        window._isDoorpiFocused = false;
        const btn = document.getElementById('overlayCancelLaunchBtn');
        if (btn && document.activeElement === btn) {
            btn.blur();
        }

        window._stopSystemAudio();
    });

    // Trava da Intro
    function setupIntroCompleteHook() {
        const onIntroComplete = () => {
            if (!window._isIntroComplete) {
                window._isIntroComplete = true;
                window._startSystemAudio();
            }
        };

        if (window.DoorpiIntro && typeof window.DoorpiIntro.runAfterIntro === 'function') {
            window.DoorpiIntro.runAfterIntro(onIntroComplete);
        } else {
            let _intro = window.DoorpiIntro;
            Object.defineProperty(window, 'DoorpiIntro', {
                get: () => _intro,
                set: (val) => {
                    _intro = val;
                    if (val && typeof val.runAfterIntro === 'function') {
                        val.runAfterIntro(onIntroComplete);
                    }
                },
                configurable: true
            });
        }
    }
    setupIntroCompleteHook();

    window.addEventListener('message', (e) => {
        if (e.data && e.data.type === 'doorpi:intro:complete') {
            if (!window._isIntroComplete) {
                window._isIntroComplete = true;
                window._startSystemAudio();
            }
        }
    });


    window._stopSystemAudio = function () {
        window._audioPlayer.pause(800);
    };

    window._pauseAmbience = window._stopSystemAudio;

    // ── OUVINTES DE FOCO DO NAVEGADOR ─────────────────────────────────────
    window.addEventListener('focus', () => {
        window.isDoorpiFocused = true;
        window._startSystemAudio();

        // Devolve o foco para o botão de cancelar se estiver na tela de loading do overlay
        const launchOverlay = document.getElementById('gameLaunchOverlay');
        if (launchOverlay && launchOverlay.classList.contains('visible') && launchOverlay.classList.contains('state-loading')) {
            const btn = document.getElementById('overlayCancelLaunchBtn');
            if (btn && btn.style.display !== 'none') {
                btn.focus();
            }
        }
    });

    window.addEventListener('blur', () => {
        window.isDoorpiFocused = false;
        const btn = document.getElementById('overlayCancelLaunchBtn');
        if (btn) {
            btn.blur();
        }
        window._stopSystemAudio();
    });

    // Remove as propriedades complexas antigas (isMediaAppActive anterior)
    window.isMediaAppActive = false;

    window.DoorpiRuntimeState = {
        running: []
    };
    window._currentWebAppConflictEntry = null;
    window._lastExecutionLockData = null;
    window._executionLockRequestUntil = 0;
    window._executionOverlayCloseTimer = 0;
    window._executionOverlayRefreshTimer = 0;
    window._executionOverlayVisualKey = '';

    function _clearExecutionOverlayCloseTimer() {
        if (window._executionOverlayCloseTimer) {
            clearTimeout(window._executionOverlayCloseTimer);
            window._executionOverlayCloseTimer = 0;
        }
    }

    function _stopExecutionOverlayRefreshLoop() {
        if (window._executionOverlayRefreshTimer) {
            clearInterval(window._executionOverlayRefreshTimer);
            window._executionOverlayRefreshTimer = 0;
        }
    }

    function _bestExecutionLockDataFromRuntime() {
        const candidates = _nonMinimizedRuntimeEntries();
        if (!candidates.length) return null;
        const candidate = candidates
            .slice()
            .sort((a, b) => _runtimeEntryPriority(b) - _runtimeEntryPriority(a))[0];
        return _buildExecutionLockDataFromRuntimeEntry(candidate);
    }

    function _executionStoreGameVisualPair(lockData) {
        if (!lockData) return null;
        const lockIsGame = lockData.channel === 'games' || lockData.kind === 'game';
        if (!lockIsGame) return null;

        const entries = Array.isArray(window.DoorpiRuntimeState?.running) ? window.DoorpiRuntimeState.running : [];
        const gameEntries = entries.filter(e => e && (e.channel === 'games' || e.kind === 'game'));
        const storeEntries = entries.filter(e => e && (e.channel === 'stores' || e.kind === 'store'));
        if (!gameEntries.length || !storeEntries.length) return null;

        const bestGame = gameEntries.slice().sort((a, b) => _runtimeEntryPriority(b) - _runtimeEntryPriority(a))[0];
        const bestStore = storeEntries.slice().sort((a, b) => _runtimeEntryPriority(b) - _runtimeEntryPriority(a))[0];
        const gameVisual = _buildExecutionLockDataFromRuntimeEntry(bestGame) || {};
        const storeVisual = _buildExecutionLockDataFromRuntimeEntry(bestStore) || {};

        const game = {
            name: gameVisual.name || lockData.name || t('genericGameName'),
            image: gameVisual.gridImage || gameVisual.heroImage || lockData.gridImage || lockData.heroImage || ''
        };
        const store = {
            name: storeVisual.name || t('genericStoreName'),
            image: storeVisual.gridImage || storeVisual.heroImage || ''
        };
        return { game, store };
    }

    function _executionOverlayVisualKeyFor(lockData) {
        const base = [
            lockData?.kind || '',
            lockData?.channel || '',
            lockData?.id || '',
            lockData?.url || '',
            lockData?.appType || '',
            lockData?.name || '',
            lockData?.heroImage || '',
            lockData?.gridImage || ''
        ].join('|');
        const pair = _executionStoreGameVisualPair(lockData);
        if (!pair) return `${base}|pair:none`;
        const pairSig = [
            pair.store?.name || '',
            pair.store?.image || '',
            pair.game?.name || '',
            pair.game?.image || ''
        ].join('|');
        return `${base}|pair:${pairSig}`;
    }

    function _executionTargetKey(data) {
        if (!data) return '';
        if (data.url) return `url:${data.url}`;
        if (data.id) return `id:${data.id}`;
        return '';
    }

    function _refreshExecutionOverlayFromRuntime() {
        if (!_isExecutionOverlayVisible()) return false;
        if (!_hasAnyRuntimeSession()) return false;

        const current = window._lastExecutionLockData || {};
        const best = _bestExecutionLockDataFromRuntime();
        let hydrated = null;

        if (best && (best.id || best.url)) {
            hydrated = _hydrateExecutionLockPayload(best);
        } else {
            hydrated = _hydrateExecutionLockPayload(current);
        }

        if (!(hydrated.id || hydrated.url)) return false;

        const prev = window._lastExecutionLockData || {};
        const prevTargetKey = _executionTargetKey(prev);
        const hydratedTargetKey = _executionTargetKey(hydrated);
        const isSameTarget = !!prevTargetKey && !!hydratedTargetKey && prevTargetKey === hydratedTargetKey;

        const next = {
            kind: hydrated.kind || '',
            channel: hydrated.channel || '',
            id: hydrated.id || '',
            url: hydrated.url || '',
            appType: hydrated.appType || '',
            name: hydrated.name || (isSameTarget ? (prev.name || '') : ''),
            heroImage: hydrated.heroImage || (isSameTarget ? (prev.heroImage || '') : ''),
            gridImage: hydrated.gridImage || (isSameTarget ? (prev.gridImage || '') : '')
        };
        const changed =
            (prev.kind || '') !== next.kind ||
            (prev.channel || '') !== next.channel ||
            (prev.id || '') !== next.id ||
            (prev.url || '') !== next.url ||
            (prev.appType || '') !== next.appType ||
            (prev.name || '') !== next.name ||
            (prev.heroImage || '') !== next.heroImage ||
            (prev.gridImage || '') !== next.gridImage;

        const nextVisualKey = _executionOverlayVisualKeyFor(next);
        if (!changed && nextVisualKey === (window._executionOverlayVisualKey || '')) return false;

        window._lastExecutionLockData = next;
        window._executionOverlayVisualKey = nextVisualKey;
        GameLaunchOverlay.showExecutionLock(next);
        return true;
    }

    function _ensureExecutionOverlayRefreshLoop() {
        if (window._executionOverlayRefreshTimer) return;
        window._executionOverlayRefreshTimer = setInterval(() => {
            if (!_hasAnyRuntimeSession()) return;
            if (!_isExecutionOverlayVisible()) return;
            _refreshExecutionOverlayFromRuntime();
        }, 260);
    }

    function _runtimeCardKey(card) {
        if (!card) return '';
        return card.dataset.gameId || card.dataset.appUrl || card.dataset.appId || card.dataset.id || '';
    }

    function _runtimeEntryMatchesCard(entry, card) {
        if (!entry || !card) return false;
        const gameId = card.dataset.gameId || '';
        const appId = card.dataset.appId || '';
        const appUrl = card.dataset.appUrl || '';
        return (!!entry.id && (entry.id === gameId || entry.id === appId || entry.id === card.dataset.id)) ||
            (!!entry.url && entry.url === appUrl);
    }

    function _runtimeEntryForCard(card) {
        return (window.DoorpiRuntimeState?.running || []).find(entry => _runtimeEntryMatchesCard(entry, card));
    }

    window.isCardRuntimeRunning = function isCardRuntimeRunning(card) {
        return !!_runtimeEntryForCard(card);
    };

    window.applyRuntimeStateToCard = function applyRuntimeStateToCard(card) {
        if (!card || card.classList.contains('add-card')) return;

        const entry = _runtimeEntryForCard(card);
        const isRunning = !!entry;
        card.classList.toggle('is-running', isRunning);
        card.dataset.runtimeStatus = isRunning ? (entry.status || 'running') : '';

        const isHomeCard = !!card.closest?.('.home-library-rail');
        let top = card.querySelector('.runtime-badge-top');
        let bottom = card.querySelector('.runtime-badge-bottom');
        let homeMark = card.querySelector('.doorpi-home-card-running-mark');

        if (isRunning) {
            const runningLabel = typeof t === 'function' ? t('runningLabel') : 'Em execução';
            if (isHomeCard) {
                top?.remove();
                bottom?.remove();
                if (!homeMark) {
                    homeMark = document.createElement('div');
                    homeMark.className = 'doorpi-home-card-running-mark';
                    homeMark.setAttribute('role', 'img');
                    homeMark.innerHTML = `
                        <svg class="doorpi-home-card-running-svg" viewBox="0 0 36 36" aria-hidden="true" focusable="false">
                            <circle class="doorpi-home-card-running-surface" cx="18" cy="18" r="16.5"></circle>
                            <path class="doorpi-home-card-running-glyph" d="M14.2 11.9c0-1.06 1.17-1.7 2.06-1.13l9.02 5.85c1 .65 1 2.11 0 2.76l-9.02 5.85c-.89.58-2.06-.06-2.06-1.13V11.9Z"></path>
                        </svg>`;
                    card.appendChild(homeMark);
                }
                homeMark.setAttribute('aria-label', runningLabel);
            } else {
                homeMark?.remove();
                if (!top) {
                    top = document.createElement('div');
                    top.className = 'runtime-badge-top';
                    card.appendChild(top);
                }
                if (!bottom) {
                    bottom = document.createElement('div');
                    bottom.className = 'runtime-badge-bottom';
                    card.appendChild(bottom);
                }

                top.textContent = runningLabel;
                bottom.textContent = typeof t === 'function' ? t('resumeLabel') : 'Retomar';
            }
        } else {
            top?.remove();
            bottom?.remove();
            homeMark?.remove();
        }

        if (isHomeCard) {
            window.updateHomeFeatureRuntimeState?.(card);
        }
    };

    function refreshRuntimeCards() {

        document.querySelectorAll('.card:not(.add-card), .nav-vertical-card').forEach(card => window.applyRuntimeStateToCard(card));
    }

    function _escapeForSelector(value) {
        const raw = String(value ?? '');
        if (!raw) return '';
        if (window.CSS && typeof window.CSS.escape === 'function') return window.CSS.escape(raw);
        return raw.replace(/["\\]/g, '\\$&');
    }

    function _runtimeCardFromEntry(entry) {
        if (!entry) return null;
        const selectors = [];
        if (entry.id) {
            const sid = _escapeForSelector(entry.id);
            selectors.push(`.card[data-game-id="${sid}"]`, `.card[data-app-id="${sid}"]`, `.nav-vertical-card[data-game-id="${sid}"]`, `.nav-vertical-card[data-app-id="${sid}"]`);
        }
        if (entry.url) {
            const surl = _escapeForSelector(entry.url);
            selectors.push(`.card[data-app-url="${surl}"]`, `.nav-vertical-card[data-app-url="${surl}"]`);
        }
        for (const selector of selectors) {
            const card = document.querySelector(selector);
            if (card) return card;
        }
        return null;
    }

    function _runtimeEntryPriority(entry) {
        if (!entry) return -9999;
        let score = 0;
        if (entry.status === 'active') score += 120;
        else if (entry.status === 'running') score += 80;
        else if (entry.status === 'minimized') score -= 40;

        if (entry.kind === 'storeInstall' || entry.appType === 'storeInstall') score += 260;
        if (entry.channel === 'games') score += 300;
        else if (entry.channel === 'stores') score += 180;
        else if (entry.channel === 'media') score += 120;

        if (entry.kind === 'game') score += 120;
        else if (entry.kind === 'storeInstall') score += 100;
        else if (entry.kind === 'store') score += 80;
        else if (entry.kind === 'exe') score += 60;
        else if (entry.kind === 'web') score += 40;
        return score;
    }

    function _buildExecutionLockDataFromRuntimeEntry(entry) {
        if (!entry) return null;
        const card = _runtimeCardFromEntry(entry);
        const nameFromCard = card?.querySelector('.title, .nav-vertical-card-title')?.textContent?.trim() || '';
        const cardImg = card?.querySelector('img')?.getAttribute('src') || '';
        const isExecutableMedia = entry.channel === 'media' && entry.kind === 'exe';
        const resolvedId = entry.id || (isExecutableMedia ? '' : (card?.dataset?.gameId || card?.dataset?.appId || ''));
        const resolvedUrl = entry.url || card?.dataset?.appUrl || '';
        const installFallbackName = (entry.kind === 'storeInstall' || entry.appType === 'storeInstall')
            ? t('storeInstallRunning')
            : '';
        const name =
            nameFromCard ||
            entry.name ||
            installFallbackName ||
            (entry.channel === 'games' ? t('runningGameName')
                : entry.channel === 'stores' ? t('runningStoreName')
                    : t('runningSessionName'));

        // Sem alvo acionável (id/url), não promovemos para evitar overlay "órfão".
        if (!resolvedId && !resolvedUrl) return null;

        return {
            kind: entry.kind || '',
            channel: entry.channel || '',
            id: resolvedId,
            url: resolvedUrl,
            appType: entry.appType || (entry.channel === 'games' ? 'game' : (entry.kind || '')),
            name,
            heroImage: card?.dataset?.staticHero || card?.dataset?.hero || entry.heroImage || '',
            gridImage: card?.dataset?.staticVertical || card?.dataset?.vertical || card?.dataset?.staticHorizontal || card?.dataset?.horizontal || entry.gridImage || cardImg || ''
        };
    }

    function _nonMinimizedRuntimeEntries() {
        return (Array.isArray(window.DoorpiRuntimeState?.running) ? window.DoorpiRuntimeState.running : [])
            .filter(entry => entry && entry.status !== 'minimized' && entry.status !== 'launching');
    }

    function _findRuntimeEntryForLockTarget(target) {
        const entries = _nonMinimizedRuntimeEntries();
        if (!entries.length) return null;

        const byId = entries.find(entry => target.id && entry.id && entry.id === target.id);
        if (byId) return byId;

        const byUrl = entries.find(entry => target.url && entry.url && entry.url === target.url);
        if (byUrl) return byUrl;

        const byKindAndChannel = entries.find(entry =>
            (!target.kind || entry.kind === target.kind) &&
            (!target.channel || entry.channel === target.channel));
        if (byKindAndChannel) return byKindAndChannel;

        return entries
            .slice()
            .sort((a, b) => _runtimeEntryPriority(b) - _runtimeEntryPriority(a))[0] || null;
    }

    function _hydrateExecutionLockPayload(raw) {
        const payload = {
            kind: raw.kind || '',
            channel: raw.channel || '',
            id: raw.id || '',
            url: raw.url || '',
            appType: raw.appType || '',
            name: raw.name || raw.gameName || '',
            heroImage: raw.heroImage || '',
            gridImage: raw.gridImage || ''
        };
        const fallbackName =
            payload.kind === 'game' || payload.channel === 'games' ? t('runningGameName') :
                payload.kind === 'storeInstall' || payload.appType === 'storeInstall' ? t('storeInstallRunning') :
                payload.kind === 'store' || payload.channel === 'stores' ? t('runningStoreName') :
                    t('runningSessionName');

        const needsVisualContext = !payload.name || (!payload.heroImage && !payload.gridImage);
        if (!needsVisualContext) return payload;

        const matchedEntry = _findRuntimeEntryForLockTarget(payload);
        const fromRuntime = _buildExecutionLockDataFromRuntimeEntry(matchedEntry);
        if (!fromRuntime) {
            if (!payload.name) payload.name = fallbackName;
            return payload;
        }

        return {
            kind: payload.kind || fromRuntime.kind || '',
            channel: payload.channel || fromRuntime.channel || '',
            id: payload.id || fromRuntime.id || '',
            url: payload.url || fromRuntime.url || '',
            appType: payload.appType || fromRuntime.appType || '',
            name: payload.name || fromRuntime.name || fallbackName,
            heroImage: payload.heroImage || fromRuntime.heroImage || '',
            gridImage: payload.gridImage || fromRuntime.gridImage || ''
        };
    }

    function _tryPromoteRuntimeToExecutionLock(force = false) {
        if (typeof postToHost !== 'function') return false;
        const launchOverlay = document.getElementById('gameLaunchOverlay');
        if (!launchOverlay) return false;
        if (!force && launchOverlay.classList.contains('execution-lock-visible')) return false;
        if (Date.now() < (window._executionLockRequestUntil || 0)) return false;

        const candidates = _nonMinimizedRuntimeEntries();
        if (!candidates.length) return false;

        const candidate = candidates
            .slice()
            .sort((a, b) => _runtimeEntryPriority(b) - _runtimeEntryPriority(a))[0];
        let data = _buildExecutionLockDataFromRuntimeEntry(candidate);
        if (!data || (!data.name && !data.id && !data.url)) return false;

        window._executionLockRequestUntil = Date.now() + 220;
        postToHost({
            action: 'requestExecutionLockFromRuntime',
            kind: data.kind || '',
            channel: data.channel || '',
            id: data.id || '',
            url: data.url || ''
        });
        return true;
    }

    function _hasAnyRuntimeSession() {
        return _nonMinimizedRuntimeEntries().length > 0;
    }

    function _hasActiveGameRuntimeSession() {
        return _nonMinimizedRuntimeEntries().some(entry =>
            entry &&
            (entry.channel === 'games' || entry.kind === 'game') &&
            (entry.status === 'running' || entry.status === 'active'));
    }

    function _shouldKeepExecutionOverlay() {
        if (Date.now() < (window._doorpiOfficialReturnSuppressUntil || 0)) return false;
        return _hasAnyRuntimeSession() || _isGpuUpdaterExecutionLockOwned();
    }

    function _ensureExecutionOverlayForActiveSession() {
        if (typeof GameLaunchOverlay === 'undefined') return false;
        const launchOverlay = document.getElementById('gameLaunchOverlay');
        const isVisibleExecution = !!(launchOverlay &&
            launchOverlay.classList.contains('visible') &&
            launchOverlay.classList.contains('execution-lock-visible'));
        if (isVisibleExecution) {
            if (!_hasAnyRuntimeSession()) {
                if (_isGpuUpdaterExecutionLockOwned()) return true;
                GameLaunchOverlay.hide();
                return false;
            }
            return _tryPromoteRuntimeToExecutionLock(true);
        }
        return _tryPromoteRuntimeToExecutionLock();
    }

    function _isExecutionOverlayVisible() {
        const launchOverlay = document.getElementById('gameLaunchOverlay');
        return !!(launchOverlay &&
            launchOverlay.classList.contains('visible') &&
            launchOverlay.classList.contains('execution-lock-visible'));
    }

    function _isGpuUpdaterExecutionLockOwned() {
        if (!_isExecutionOverlayVisible()) return false;
        const lock = window._lastExecutionLockData || {};
        return lock.kind === 'gpuUpdater' ||
            lock.appType === 'gpuUpdater' ||
            lock.channel === 'gpu';
    }

    function _isWaitingForValidGameWindowOverlayVisible() {
        const launchOverlay = document.getElementById('gameLaunchOverlay');
        if (!launchOverlay) return false;
        if (!launchOverlay.classList.contains('visible')) return false;
        if (!launchOverlay.classList.contains('state-loading')) return false;
        // A tela "aguardando janela do jogo" só aparece quando o botão de cancelar já foi liberado.
        const cancelBtn = document.getElementById('overlayCancelLaunchBtn');
        return !!(cancelBtn && cancelBtn.style.display !== 'none');
    }

    function _isAnyLaunchLoadingOverlayVisible() {
        const launchOverlay = document.getElementById('gameLaunchOverlay');
        if (!launchOverlay) return false;
        if (!launchOverlay.classList.contains('visible')) return false;
        if (launchOverlay.classList.contains('execution-lock-visible')) return false;
        return launchOverlay.classList.contains('state-loading');
    }

    function _resolveRuntimeEntryName(entry) {
        if (!entry) return '';
        if (entry.name) return entry.name;
        const card = _runtimeCardFromEntry(entry);
        return card?.querySelector('.title, .nav-vertical-card-title')?.textContent?.trim() || '';
    }

    function _buildClosePayloadFromRuntimeEntry(entry) {
        if (!entry) return null;
        const kind = (entry.kind || '').toLowerCase();
        const appType = kind === 'web' ? 'webview'
            : kind === 'store' ? 'store'
                : kind === 'game' ? 'game'
                    : 'exe';
        return {
            id: entry.id || '',
            url: entry.url || '',
            channel: entry.channel || '',
            appType
        };
    }

    function _normalizeRuntimeTarget(value) {
        return String(value || '')
            .trim()
            .replace(/^"|"$/g, '')
            .replace(/\\/g, '/')
            .replace(/\/+$/, '')
            .toLowerCase();
    }

    function _runtimeEntryMatchesLaunchTarget(entry, item, launchId) {
        if (!entry) return false;

        const runtimeTargets = [entry.id, entry.url]
            .map(_normalizeRuntimeTarget)
            .filter(Boolean);
        const launchTargets = [item?.id, item?.url, launchId]
            .map(_normalizeRuntimeTarget)
            .filter(Boolean);

        return runtimeTargets.some(runtimeTarget => launchTargets.includes(runtimeTarget));
    }

    function _findSessionConflictEntry(item, launchId) {
        const entries = Array.isArray(window.DoorpiRuntimeState?.running) ? window.DoorpiRuntimeState.running : [];
        const channel = (item?.channel || '').toLowerCase();
        const appType = (item?.appType || '').toLowerCase();

        if (channel === 'games') {
            return entries.find(e =>
                (e.channel === 'games' || e.kind === 'game') &&
                !!e.id &&
                !_runtimeEntryMatchesLaunchTarget(e, item, launchId)
            ) || null;
        }

        if (channel === 'stores') {
            return entries.find(e =>
                (e.channel === 'stores' || e.kind === 'store') &&
                !!e.id &&
                !_runtimeEntryMatchesLaunchTarget(e, item, launchId)
            ) || null;
        }

        if (channel === 'media') {
            if (appType === 'webview' || appType === 'browser') {
                const runningWeb = entries.find(e =>
                    e.channel === 'media' &&
                    e.kind === 'web' &&
                    !_runtimeEntryMatchesLaunchTarget(e, item, launchId)
                );
                if (runningWeb) return runningWeb;

                const rememberedWeb = window._currentWebAppConflictEntry;
                if (rememberedWeb &&
                    rememberedWeb.channel === 'media' &&
                    rememberedWeb.kind === 'web' &&
                    !_runtimeEntryMatchesLaunchTarget(rememberedWeb, item, launchId)) {
                    return rememberedWeb;
                }

                return null;
            }

            if (appType === 'exe') {
                // Executaveis possuem sessoes independentes. Clicar no mesmo alvo
                // restaura a sessao existente; alvos diferentes podem coexistir.
                return null;
            }
        }

        return null;
    }

    let _sessionConflictOverlay = null;
    let _sessionConflictClosePayload = null;
    let _sessionConflictReturnFocusEl = null;


    function _ensureSessionConflictOverlay() {
        if (_sessionConflictOverlay) return _sessionConflictOverlay;

        const style = document.createElement('style');
        style.textContent = `
            #sessionConflictOverlay {
                position: fixed;
                inset: 0;
                z-index: 40000;
                display: none;
                align-items: center;
                justify-content: center;
                padding: 48px;
                background:
                    radial-gradient(circle at 50% 48%, rgba(255,255,255,0.07), transparent 28%),
                    rgba(2, 3, 9, 0.82);
                backdrop-filter: blur(18px) saturate(1.2);
                -webkit-backdrop-filter: blur(18px) saturate(1.2);
            }
            #sessionConflictOverlay.visible { display: flex; }
            #sessionConflictCard {
                width: min(720px, 92vw);
                min-height: 228px;
                border-radius: 8px;
                border: 1px solid rgba(255,255,255,.14);
                background:
                    linear-gradient(180deg, rgba(18,20,34,.92), rgba(7,8,16,.96)),
                    rgba(8,9,18,.96);
                box-shadow: 0 34px 90px rgba(0,0,0,.68), inset 0 1px 0 rgba(255,255,255,.08);
                padding: 0;
                display: flex;
                overflow: hidden;
                color: #fff;
                transform: translateY(8px) scale(.985);
                opacity: 0;
                transition: transform .22s cubic-bezier(.22,1,.36,1), opacity .18s ease;
            }
            #sessionConflictOverlay.visible #sessionConflictCard {
                transform: translateY(0) scale(1);
                opacity: 1;
            }
            #sessionConflictAccent {
                width: 4px;
                flex: 0 0 4px;
                background: linear-gradient(180deg, rgba(255,255,255,.92), rgba(255,255,255,.16));
                box-shadow: 0 0 24px rgba(255,255,255,.22);
            }
            #sessionConflictBody {
                min-width: 0;
                flex: 1;
                display: grid;
                grid-template-columns: minmax(0, 1fr) auto;
                grid-template-rows: auto 1fr auto;
                column-gap: 28px;
                row-gap: 14px;
                padding: 28px 30px 24px 32px;
            }
            #sessionConflictKicker {
                grid-column: 1 / -1;
                display: inline-flex;
                align-items: center;
                width: fit-content;
                color: rgba(255,255,255,.48);
                font-family: 'Outfit', sans-serif;
                font-size: .72rem;
                font-weight: 800;
                letter-spacing: .14em;
                line-height: 1;
                text-transform: uppercase;
            }
            #sessionConflictCopy {
                min-width: 0;
                display: flex;
                flex-direction: column;
                justify-content: center;
                gap: 10px;
            }
            #sessionConflictTitle {
                margin: 0;
                color: #fff;
                font-family: 'Outfit', sans-serif;
                font-size: 1.42rem;
                font-weight: 700;
                line-height: 1.08;
                letter-spacing: 0;
            }
            #sessionConflictMessage {
                margin: 0;
                max-width: 46ch;
                color: rgba(255,255,255,.64);
                font-family: 'Outfit', sans-serif;
                font-size: .98rem;
                font-weight: 500;
                line-height: 1.46;
                letter-spacing: 0;
            }
            #sessionConflictHint {
                margin: 2px 0 0;
                color: rgba(255,255,255,.36);
                font-family: 'Outfit', sans-serif;
                font-size: .8rem;
                font-weight: 600;
                line-height: 1.35;
                letter-spacing: 0;
            }
            #sessionConflictActions {
                grid-row: 2 / 4;
                grid-column: 2;
                display: flex;
                flex-direction: column;
                justify-content: center;
                align-items: stretch;
                gap: 10px;
                width: 212px;
                pointer-events: all;
            }
            #sessionConflictActions .conflict-action {
                position: relative;
                min-width: 0;
                width: 100%;
                min-height: 54px;
                border-radius: 8px;
                border: 1px solid rgba(255,255,255,.14);
                border-bottom-color: rgba(0,0,0,.38);
                background: rgba(255,255,255,.055);
                color: rgba(255,255,255,.76);
                font-family: 'Outfit', sans-serif;
                font-size: .95rem;
                font-weight: 800;
                line-height: 1;
                letter-spacing: 0;
                padding: 0 16px;
                outline: none;
                cursor: pointer;
                display: inline-flex;
                align-items: center;
                justify-content: flex-start;
                gap: 10px;
                white-space: nowrap;
                overflow: hidden;
                transition: transform .16s ease, background .16s ease, color .16s ease, border-color .16s ease, box-shadow .16s ease;
            }
            #sessionConflictActions .conflict-action .action-text {
                min-width: 0;
                overflow: hidden;
                text-overflow: ellipsis;
            }
            #sessionConflictActions .conflict-action.primary {
                background: #fff;
                color: #060714;
                border-color: #fff;
                box-shadow: 0 14px 34px rgba(255,255,255,.17);
            }
            #sessionConflictActions .conflict-action.secondary {
                color: rgba(255,255,255,.58);
                border-color: rgba(255,255,255,.10);
                background: rgba(255,255,255,.035);
            }
            #sessionConflictActions .conflict-action:focus,
            #sessionConflictActions .conflict-action:hover {
                transform: translateY(-2px);
                box-shadow: 0 18px 42px rgba(255,255,255,.20), 0 0 0 2px rgba(255,255,255,.12);
            }
            #sessionConflictActions .conflict-action.secondary:focus,
            #sessionConflictActions .conflict-action.secondary:hover {
                background: rgba(255,255,255,.08);
                border-color: rgba(255,255,255,.22);
                color: #fff;
            }
            @media (max-width: 760px) {
                #sessionConflictOverlay {
                    padding: 20px;
                    align-items: flex-end;
                }
                #sessionConflictCard {
                    width: 100%;
                    min-height: 0;
                }
                #sessionConflictBody {
                    grid-template-columns: 1fr;
                    row-gap: 18px;
                    padding: 24px 22px 22px;
                }
                #sessionConflictActions {
                    grid-row: auto;
                    grid-column: 1;
                    width: 100%;
                    flex-direction: row;
                }
                #sessionConflictActions .conflict-action {
                    justify-content: center;
                    flex: 1 1 0;
                    min-height: 50px;
                }
            }
            @media (max-width: 440px) {
                #sessionConflictActions {
                    flex-direction: column;
                }
            }
        `;
        document.head.appendChild(style);

        const overlay = document.createElement('div');
        overlay.id = 'sessionConflictOverlay';
        overlay.innerHTML = `
            <div id="sessionConflictCard" role="dialog" aria-modal="true" aria-label="${typeof t === 'function' ? t('sessionConflictAriaLabel') : 'Conflito de sessão'}">
                <div id="sessionConflictAccent" aria-hidden="true"></div>
                <div id="sessionConflictBody">
                    <div id="sessionConflictKicker">${typeof t === 'function' ? t('sessionConflictActiveKicker') : 'Sessão ativa'}</div>
                    <div id="sessionConflictCopy">
                        <h3 id="sessionConflictTitle">${typeof t === 'function' ? t('sessionConflictTitle') : 'Sessão em andamento'}</h3>
                        <p id="sessionConflictMessage">${typeof t === 'function' ? t('sessionConflictDefaultMessage') : 'Uma sessão já está ativa. Encerre a sessão atual para iniciar outra.'}</p>
                        <p id="sessionConflictHint">${typeof t === 'function' ? t('sessionConflictHint') : 'O Doorpi mantém uma sessão por vez para evitar sobreposição de janelas.'}</p>
                    </div>
                    <div id="sessionConflictActions">
                        <button id="sessionConflictClose" class="conflict-action primary" type="button" tabindex="0">
                            <span class="action-text">${typeof t === 'function' ? t('sessionConflictClose') : 'Encerrar'}</span>
                        </button>
                        <button id="sessionConflictCancel" class="conflict-action secondary" type="button" tabindex="0">
                            <span class="action-text">${typeof t === 'function' ? t('sessionConflictCancel') : 'Cancelar'}</span>
                        </button>
                    </div>
                </div>
            </div>
        `;
        document.body.appendChild(overlay);

        const cancelBtn = overlay.querySelector('#sessionConflictCancel');
        const closeBtn = overlay.querySelector('#sessionConflictClose');

        const movePopupFocus = (direction) => {
            const items = window.getSessionConflictPopupItems?.() || [];
            if (!items.length) return false;

            const currentIndex = items.indexOf(document.activeElement);
            const step = direction === 'RIGHT' || direction === 'DOWN' ? 1 : -1;
            const nextIndex = currentIndex < 0
                ? 0
                : (currentIndex + step + items.length) % items.length;
            items[nextIndex]?.focus();
            return true;
        };

        window.moveSessionConflictPopupFocus = movePopupFocus;
        window.cancelSessionConflictPopup = function () {
            if (!window.isSessionConflictPopupOpen?.()) return false;
            cancelBtn?.click();
            return true;
        };
        window.activateSessionConflictPopup = function () {
            if (!window.isSessionConflictPopupOpen?.()) return false;
            const active = document.activeElement;
            if (active && overlay.contains(active) && typeof active.click === 'function') active.click();
            else closeBtn?.click();
            return true;
        };

        document.addEventListener('focusin', (event) => {
            if (!overlay.classList.contains('visible') || overlay.contains(event.target)) return;
            event.stopImmediatePropagation();
            queueMicrotask(() => closeBtn?.focus());
        }, true);

        cancelBtn?.addEventListener('click', () => {
            window.hideSessionConflictPopup?.(true);
        });
        closeBtn?.addEventListener('click', () => {
            const payload = _sessionConflictClosePayload;
            window.hideSessionConflictPopup?.(true);
            if (payload) {
                if (payload.action === 'closeAllSessionsForStoreDownload') {
                    postToHost({
                        action: 'closeAllSessionsForStoreDownload',
                        storeId: payload.storeId || '',
                        url: payload.url || '',
                        name: payload.name || ''
                    });
                    return;
                }
                if (payload.action === 'closeAllSessionsForGpuUpdater') {
                    postToHost({
                        action: 'closeAllSessionsForGpuUpdater',
                        updaterId: payload.updaterId || ''
                    });
                    return;
                }

                postToHost({
                    action: 'closeRunningItem',
                    id: payload.id || '',
                    url: payload.url || '',
                    channel: payload.channel || '',
                    appType: payload.appType || ''
                });
            }
        });

        _sessionConflictOverlay = overlay;
        return overlay;
    }

    window.isSessionConflictPopupOpen = function () {
        return !!(_sessionConflictOverlay && _sessionConflictOverlay.classList.contains('visible'));
    };

    window.getSessionConflictPopupItems = function () {
        if (!window.isSessionConflictPopupOpen()) return [];
        return Array.from(_sessionConflictOverlay.querySelectorAll('#sessionConflictActions button'))
            .filter(el => !el.disabled && el.offsetWidth > 0 && el.offsetHeight > 0);
    };

    window.hideSessionConflictPopup = function (restoreFocus = true) {
        if (!_sessionConflictOverlay) return;
        _sessionConflictOverlay.classList.remove('visible');
        _sessionConflictClosePayload = null;
        if (restoreFocus) {
            const target = _sessionConflictReturnFocusEl;
            _sessionConflictReturnFocusEl = null;
            setTimeout(() => {
                if (target && document.contains(target) && typeof target.focus === 'function') {
                    target.focus();
                } else {
                    recoverGlobalFocus?.();
                }
            }, 0);
        } else {
            _sessionConflictReturnFocusEl = null;
        }
    };

    window.showSessionConflictPopup = function ({
        closePayload,
        runningName,
        title,
        message,
        hint,
        kicker,
        confirmText,
        cancelText
    } = {}) {
        const overlay = _ensureSessionConflictOverlay();
        const wasVisible = overlay.classList.contains('visible');
        _sessionConflictClosePayload = closePayload || null;
        if (!wasVisible) {
            _sessionConflictReturnFocusEl = document.activeElement;
        }

        const kickerEl = overlay.querySelector('#sessionConflictKicker');
        const titleEl = overlay.querySelector('#sessionConflictTitle');
        const messageEl = overlay.querySelector('#sessionConflictMessage');
        const hintEl = overlay.querySelector('#sessionConflictHint');
        const cancelBtn = overlay.querySelector('#sessionConflictCancel');
        const closeBtn = overlay.querySelector('#sessionConflictClose');

        const titleText = title || (typeof t === 'function' ? t('sessionConflictTitle') : 'Processo/Jogo em andamento');
        const fallbackName = typeof t === 'function' ? t('sessionConflictCurrent') : 'atual';
        const baseMessage = message || (typeof t === 'function' ? t('sessionConflictMessage') : 'Deseja encerrar o processo/jogo {name}?');
        const resolvedName = runningName || fallbackName;
        const messageText = baseMessage.replace('{name}', resolvedName);

        if (kickerEl) kickerEl.textContent = typeof t === 'function' ? t('sessionConflictKicker') : 'Sessão ativa';
        if (titleEl) titleEl.textContent = titleText;
        if (messageEl) messageEl.textContent = messageText;
        if (hintEl) hintEl.textContent = typeof t === 'function' ? t('sessionConflictHint') : 'O Doorpi mantém uma sessão por vez para evitar sobreposição de janelas.';
        if (cancelBtn) {
            const textEl = cancelBtn.querySelector('.action-text');
            if (textEl) textEl.textContent = typeof t === 'function' ? t('sessionConflictCancel') : 'Cancelar';
        }
        if (closeBtn) {
            const textEl = closeBtn.querySelector('.action-text');
            if (textEl) textEl.textContent = typeof t === 'function' ? t('sessionConflictClose') : 'Encerrar';
        }

        if (kickerEl && kicker) kickerEl.textContent = kicker;
        if (hintEl && hint) hintEl.textContent = hint;
        if (cancelBtn && cancelText) {
            const textEl = cancelBtn.querySelector('.action-text');
            if (textEl) textEl.textContent = cancelText;
        }
        if (closeBtn && confirmText) {
            const textEl = closeBtn.querySelector('.action-text');
            if (textEl) textEl.textContent = confirmText;
        }

        overlay.classList.add('visible');
        if (!wasVisible) {
            requestAnimationFrame(() => requestAnimationFrame(() => {
                closeBtn?.focus();
                if (typeof updateGamepadUI === 'function') updateGamepadUI(isGamepadConnected, _controllerType);
            }));
        }
    };

    window.hasStoreDownloadBlockingRuntime = function () {
        const entries = Array.isArray(window.DoorpiRuntimeState?.running) ? window.DoorpiRuntimeState.running : [];
        return entries.some(entry =>
            entry &&
            entry.kind !== 'storeInstall' &&
            entry.appType !== 'storeInstall'
        );
    };

    window.showStoreDownloadSessionConflict = function ({ storeId, url, name } = {}) {
        window.showSessionConflictPopup?.({
            closePayload: {
                action: 'closeAllSessionsForStoreDownload',
                storeId: storeId || '',
                url: url || '',
                name: name || ''
            },
            kicker: typeof t === 'function' ? t('storeDownloadConflictKicker', 'Loja em uso') : 'Loja em uso',
            title: typeof t === 'function' ? t('storeDownloadConflictTitle', 'Feche as tarefas abertas') : 'Feche as tarefas abertas',
            message: typeof t === 'function'
                ? t('storeDownloadConflictMessage', 'Para instalar uma loja, o Doorpi precisa encerrar jogos, apps e lojas em execução.')
                : 'Para instalar uma loja, o Doorpi precisa encerrar jogos, apps e lojas em execução.',
            hint: typeof t === 'function'
                ? t('storeDownloadConflictHint', 'Escolha encerrar tudo agora ou cancele para voltar.')
                : 'Escolha encerrar tudo agora ou cancele para voltar.',
            confirmText: typeof t === 'function' ? t('storeDownloadConflictCloseAll', 'Encerrar processos') : 'Encerrar processos',
            cancelText: typeof t === 'function' ? t('sessionConflictCancel') : 'Cancelar'
        });
    };

    window.showGpuUpdaterSessionConflict = function ({ updaterId, name } = {}) {
        window.showSessionConflictPopup?.({
            closePayload: {
                action: 'closeAllSessionsForGpuUpdater',
                updaterId: updaterId || ''
            },
            kicker: t('gpuUpdaterConflictKicker'),
            title: t('gpuUpdaterConflictTitle'),
            message: t('gpuUpdaterConflictMessage'),
            hint: t('gpuUpdaterConflictHint'),
            confirmText: t('gpuUpdaterConflictCloseAll'),
            cancelText: t('sessionConflictCancel'),
            runningName: name || ''
        });
    };

    window._handleSessionConflictFromLaunch = function (item, launchId) {
        const entry = _findSessionConflictEntry(item, launchId);
        if (!entry) return false;
        window.showSessionConflictPopup?.({
            closePayload: _buildClosePayloadFromRuntimeEntry(entry),
            runningName: _resolveRuntimeEntryName(entry)
        });
        return true;
    };

    let _gameFocusFallbackOverlay = null;
    let _gameFocusFallbackPayload = null;
    let _gameFocusFallbackReturnFocusEl = null;

    function _ensureGameFocusFallbackOverlay() {
        if (_gameFocusFallbackOverlay) return _gameFocusFallbackOverlay;

        const style = document.createElement('style');
        style.textContent = `
            #gameFocusFallbackOverlay {
                position: fixed;
                inset: 0;
                z-index: 13600;
                display: none;
                align-items: center;
                justify-content: center;
                padding: 48px;
                background:
                    radial-gradient(circle at 50% 48%, rgba(255,255,255,0.08), transparent 28%),
                    rgba(2, 3, 9, 0.82);
                backdrop-filter: blur(18px) saturate(1.2);
                -webkit-backdrop-filter: blur(18px) saturate(1.2);
            }
            #gameFocusFallbackOverlay.visible { display: flex; }
            #gameFocusFallbackCard {
                width: min(720px, 92vw);
                min-height: 228px;
                border-radius: 8px;
                border: 1px solid rgba(255,255,255,.14);
                background:
                    linear-gradient(180deg, rgba(18,20,34,.92), rgba(7,8,16,.96)),
                    rgba(8,9,18,.96);
                box-shadow: 0 34px 90px rgba(0,0,0,.68), inset 0 1px 0 rgba(255,255,255,.08);
                padding: 0;
                display: flex;
                overflow: hidden;
                color: #fff;
                transform: translateY(8px) scale(.985);
                opacity: 0;
                transition: transform .22s cubic-bezier(.22,1,.36,1), opacity .18s ease;
            }
            #gameFocusFallbackOverlay.visible #gameFocusFallbackCard {
                transform: translateY(0) scale(1);
                opacity: 1;
            }
            #gameFocusFallbackAccent {
                width: 4px;
                flex: 0 0 4px;
                background: linear-gradient(180deg, #ffffff, rgba(255,255,255,.18));
                box-shadow: 0 0 24px rgba(255,255,255,.28);
            }
            #gameFocusFallbackBody {
                min-width: 0;
                flex: 1;
                display: grid;
                grid-template-columns: minmax(0, 1fr) auto;
                grid-template-rows: auto 1fr auto;
                column-gap: 28px;
                row-gap: 14px;
                padding: 28px 30px 24px 32px;
            }
            #gameFocusFallbackKicker {
                grid-column: 1 / -1;
                display: inline-flex;
                align-items: center;
                width: fit-content;
                color: rgba(255,255,255,.48);
                font-family: 'Outfit', sans-serif;
                font-size: .72rem;
                font-weight: 800;
                letter-spacing: .14em;
                line-height: 1;
                text-transform: uppercase;
            }
            #gameFocusFallbackCopy {
                min-width: 0;
                display: flex;
                flex-direction: column;
                justify-content: center;
                gap: 10px;
            }
            #gameFocusFallbackTitle {
                margin: 0;
                color: #fff;
                font-family: 'Outfit', sans-serif;
                font-size: 1.42rem;
                font-weight: 700;
                line-height: 1.08;
                letter-spacing: 0;
            }
            #gameFocusFallbackMessage {
                margin: 0;
                max-width: 46ch;
                color: rgba(255,255,255,.64);
                font-family: 'Outfit', sans-serif;
                font-size: .98rem;
                font-weight: 500;
                line-height: 1.46;
                letter-spacing: 0;
            }
            #gameFocusFallbackHint {
                margin: 2px 0 0;
                color: rgba(255,255,255,.36);
                font-family: 'Outfit', sans-serif;
                font-size: .8rem;
                font-weight: 600;
                line-height: 1.35;
                letter-spacing: 0;
            }
            #gameFocusFallbackActions {
                grid-row: 2 / 4;
                grid-column: 2;
                display: flex;
                flex-direction: column;
                justify-content: center;
                align-items: stretch;
                gap: 10px;
                width: 212px;
                pointer-events: all;
            }
            #gameFocusFallbackActions .fallback-action {
                position: relative;
                min-width: 0;
                width: 100%;
                min-height: 54px;
                border-radius: 8px;
                border: 1px solid rgba(255,255,255,.14);
                border-bottom-color: rgba(0,0,0,.38);
                background: rgba(255,255,255,.055);
                color: rgba(255,255,255,.76);
                font-family: 'Outfit', sans-serif;
                font-size: .95rem;
                font-weight: 800;
                line-height: 1;
                letter-spacing: 0;
                padding: 0 16px;
                outline: none;
                cursor: pointer;
                display: inline-flex;
                align-items: center;
                justify-content: flex-start;
                gap: 10px;
                white-space: nowrap;
                overflow: hidden;
                transition: transform .16s ease, background .16s ease, color .16s ease, border-color .16s ease, box-shadow .16s ease;
            }
            #gameFocusFallbackActions .fallback-action .action-text {
                min-width: 0;
                overflow: hidden;
                text-overflow: ellipsis;
            }
            #gameFocusFallbackActions .fallback-action.primary {
                background: #fff;
                color: #060714;
                border-color: #fff;
                box-shadow: 0 14px 34px rgba(255,255,255,.17);
            }
            #gameFocusFallbackActions .fallback-action.secondary {
                color: rgba(255,255,255,.58);
                border-color: rgba(255,255,255,.10);
                background: rgba(255,255,255,.035);
            }
            #gameFocusFallbackActions .fallback-action:focus,
            #gameFocusFallbackActions .fallback-action:hover {
                transform: translateY(-2px);
                box-shadow: 0 18px 42px rgba(255,255,255,.20), 0 0 0 2px rgba(255,255,255,.12);
            }
            #gameFocusFallbackActions .fallback-action.secondary:focus,
            #gameFocusFallbackActions .fallback-action.secondary:hover {
                background: rgba(255,255,255,.08);
                border-color: rgba(255,255,255,.22);
                color: #fff;
            }
            @media (max-width: 760px) {
                #gameFocusFallbackOverlay {
                    padding: 20px;
                    align-items: flex-end;
                }
                #gameFocusFallbackCard {
                    width: 100%;
                    min-height: 0;
                }
                #gameFocusFallbackBody {
                    grid-template-columns: 1fr;
                    row-gap: 18px;
                    padding: 24px 22px 22px;
                }
                #gameFocusFallbackActions {
                    grid-row: auto;
                    grid-column: 1;
                    width: 100%;
                    flex-direction: row;
                }
                #gameFocusFallbackActions .fallback-action {
                    justify-content: center;
                    flex: 1 1 0;
                    min-height: 50px;
                }
            }
            @media (max-width: 440px) {
                #gameFocusFallbackActions {
                    flex-direction: column;
                }
            }
        `;
        document.head.appendChild(style);

        const overlay = document.createElement('div');
        overlay.id = 'gameFocusFallbackOverlay';
        overlay.innerHTML = `
            <div id="gameFocusFallbackCard" role="dialog" aria-modal="true" aria-label="Restauracao manual">
                <div id="gameFocusFallbackAccent" aria-hidden="true"></div>
                <div id="gameFocusFallbackBody">
                    <div id="gameFocusFallbackKicker">Foco da janela</div>
                    <div id="gameFocusFallbackCopy">
                        <h3 id="gameFocusFallbackTitle">Janela pronta</h3>
                        <p id="gameFocusFallbackMessage">A janela do jogo foi detectada, mas o Windows manteve o Doorpi em primeiro plano.</p>
                        <p id="gameFocusFallbackHint">Use o alternador do Windows para escolher a janela ativa.</p>
                    </div>
                    <div id="gameFocusFallbackActions">
                        <button id="gameFocusFallbackManual" class="fallback-action primary" type="button" tabindex="0">
                            <span class="action-text">Escolher janela</span>
                        </button>
                        <button id="gameFocusFallbackClose" class="fallback-action secondary" type="button" tabindex="0">
                            <span class="action-text">Encerrar</span>
                        </button>
                    </div>
                </div>
            </div>
        `;
        document.body.appendChild(overlay);

        overlay.querySelector('#gameFocusFallbackManual')?.addEventListener('click', () => {
            const payload = _gameFocusFallbackPayload;
            if (payload?.mode === 'hung') {
                window.hideGameFocusFallbackPopup?.(false);
                postToHost({
                    action: 'closeRunningItem',
                    id: payload.id || '',
                    url: '',
                    channel: 'games',
                    appType: 'game'
                });
                return;
            }
            window.hideGameFocusFallbackPopup?.(false);
            postToHost({ action: 'manualGameWindowRestore' });
        });
        overlay.querySelector('#gameFocusFallbackClose')?.addEventListener('click', () => {
            const payload = _gameFocusFallbackPayload;
            if (payload?.mode === 'hung') {
                window.hideGameFocusFallbackPopup?.(true);
                return;
            }
            window.hideGameFocusFallbackPopup?.(true);
            postToHost({
                action: 'closeRunningItem',
                id: payload?.id || '',
                url: payload?.url || '',
                channel: payload?.channel || 'games',
                appType: payload?.appType || 'game'
            });
        });

        _gameFocusFallbackOverlay = overlay;
        return overlay;
    }

    window.isGameFocusFallbackPopupOpen = function () {
        return !!(_gameFocusFallbackOverlay && _gameFocusFallbackOverlay.classList.contains('visible'));
    };

    window.getGameFocusFallbackPopupItems = function () {
        if (!window.isGameFocusFallbackPopupOpen()) return [];
        return Array.from(_gameFocusFallbackOverlay.querySelectorAll('#gameFocusFallbackActions button'))
            .filter(el => !el.disabled && el.offsetWidth > 0 && el.offsetHeight > 0);
    };

    window.hideGameFocusFallbackPopup = function (restoreFocus = true) {
        if (!_gameFocusFallbackOverlay) return;
        _gameFocusFallbackOverlay.classList.remove('visible');
        _gameFocusFallbackPayload = null;
        if (restoreFocus) {
            const target = _gameFocusFallbackReturnFocusEl;
            _gameFocusFallbackReturnFocusEl = null;
            setTimeout(() => {
                if (target && document.contains(target) && typeof target.focus === 'function') {
                    target.focus();
                } else {
                    recoverGlobalFocus?.();
                }
            }, 0);
        } else {
            _gameFocusFallbackReturnFocusEl = null;
        }
    };

    window.showGameFocusFallbackPopup = function ({ id, name, mode = 'focus' } = {}) {
        const overlay = _ensureGameFocusFallbackOverlay();
        const wasVisible = overlay.classList.contains('visible');
        if (!wasVisible) _gameFocusFallbackReturnFocusEl = document.activeElement;

        const fallbackName = name || (typeof t === 'function' ? t('sessionConflictCurrent') : 'atual');
        const isHung = mode === 'hung';
        _gameFocusFallbackPayload = { id: id || '', channel: 'games', appType: 'game', mode };

        const kickerEl = overlay.querySelector('#gameFocusFallbackKicker');
        const titleEl = overlay.querySelector('#gameFocusFallbackTitle');
        const messageEl = overlay.querySelector('#gameFocusFallbackMessage');
        const hintEl = overlay.querySelector('#gameFocusFallbackHint');
        const manualBtn = overlay.querySelector('#gameFocusFallbackManual');
        const closeBtn = overlay.querySelector('#gameFocusFallbackClose');

        const title = isHung
            ? (typeof t === 'function' ? t('gameHungTitle') : 'O jogo não está respondendo')
            : (typeof t === 'function' ? t('gameFocusFallbackTitle') : 'Janela do jogo detectada');
        const message = (isHung
            ? (typeof t === 'function' ? t('gameHungMessage') : '{name} não está respondendo. Deseja encerrar o processo?')
            : (typeof t === 'function'
                ? t('gameFocusFallbackMessage')
                : 'A janela de {name} foi encontrada, mas o Windows manteve o Doorpi em primeiro plano. Deseja escolher a janela manualmente pelo alternador nativo?'))
            .replace('{name}', fallbackName);

        if (kickerEl) kickerEl.textContent = isHung
            ? (typeof t === 'function' ? t('gameHungKicker') : 'Processo não respondendo')
            : (typeof t === 'function' ? t('gameFocusFallbackKicker') : 'Foco da janela');
        if (titleEl) titleEl.textContent = title;
        if (messageEl) messageEl.textContent = message;
        if (hintEl) hintEl.textContent = isHung
            ? (typeof t === 'function' ? t('gameHungHint') : 'Você pode continuar aguardando e tentar novamente depois.')
            : (typeof t === 'function' ? t('gameFocusFallbackHint') : 'Use o alternador do Windows para escolher a janela ativa.');
        if (manualBtn) {
            const textEl = manualBtn.querySelector('.action-text');
            if (textEl) textEl.textContent = isHung
                ? (typeof t === 'function' ? t('gameHungTerminate') : 'Encerrar jogo')
                : (typeof t === 'function' ? t('gameFocusFallbackManual') : 'Escolher janela');
        }
        if (closeBtn) {
            const textEl = closeBtn.querySelector('.action-text');
            if (textEl) textEl.textContent = isHung
                ? (typeof t === 'function' ? t('gameHungWait') : 'Continuar aguardando')
                : (typeof t === 'function' ? t('gameFocusFallbackClose') : 'Encerrar');
        }

        overlay.classList.add('visible');
        if (!wasVisible) {
            setTimeout(() => {
                manualBtn?.focus();
                if (typeof updateGamepadUI === 'function') updateGamepadUI(isGamepadConnected, _controllerType);
            }, 0);
        }
    };

    window._rememberLaunchedWebAppForConflict = function (item, launchId) {
        if (!item) return;
        const appType = (item.appType || '').toLowerCase();
        if (item.channel !== 'media' || (appType !== 'webview' && appType !== 'browser')) return;

        window._currentWebAppConflictEntry = {
            channel: 'media',
            kind: 'web',
            url: launchId || item.url || item.id || '',
            name: item.name || '',
            heroImage: item.hero || item.staticHero || '',
            gridImage: item.staticVertical || item.vertical || item.staticHorizontal || item.horizontal || ''
        };
    };

    function _syncWebAppConflictEntryFromRuntime() {
        const running = Array.isArray(window.DoorpiRuntimeState?.running) ? window.DoorpiRuntimeState.running : [];
        const webEntry = running.find(e => e && e.channel === 'media' && e.kind === 'web');
        if (webEntry) {
            window._currentWebAppConflictEntry = webEntry;
        } else {
            window._currentWebAppConflictEntry = null;
        }
    }

    // ── TRAVA DE SEGURANÇA DA INTRO ────────────────────────────────────────
    function setupIntroCompleteHook() {
        const onIntroComplete = () => {
            if (!window._isIntroComplete) {
                window._isIntroComplete = true;
                window._startSystemAudio();
            }
        };

        if (window.DoorpiIntro && typeof window.DoorpiIntro.runAfterIntro === 'function') {
            window.DoorpiIntro.runAfterIntro(onIntroComplete);
        } else {
            let _intro = window.DoorpiIntro;
            Object.defineProperty(window, 'DoorpiIntro', {
                get: () => _intro,
                set: (val) => {
                    _intro = val;
                    if (val && typeof val.runAfterIntro === 'function') {
                        val.runAfterIntro(onIntroComplete);
                    }
                },
                configurable: true
            });
        }
    }
    setupIntroCompleteHook();

    window.addEventListener('message', (e) => {
        if (e.data && e.data.type === 'doorpi:intro:complete') {
            if (!window._isIntroComplete) {
                window._isIntroComplete = true;
                window._startSystemAudio();
            }
        }
    });
    // ──────────────────────────────────────────────────────────────────────
    const PLATFORMS = {
        Steam: {
            type: 'svg',
            icon: `<svg viewBox="0 0 24 24" fill="#1b9bd4" xmlns="http://www.w3.org/2000/svg"><path d="M11.979 0C5.678 0 .511 4.86.022 11.037l6.432 2.658c.545-.371 1.203-.59 1.912-.59.063 0 .125.004.188.006l2.861-4.142V8.91c0-2.495 2.028-4.524 4.524-4.524 2.494 0 4.524 2.031 4.524 4.527s-2.03 4.525-4.524 4.525h-.105l-4.076 2.911c0 .052.004.105.004.159 0 1.875-1.515 3.396-3.39 3.396-1.635 0-3.016-1.173-3.331-2.727L.436 15.27C1.862 20.307 6.486 24 11.979 24c6.627 0 11.999-5.373 11.999-12S18.605 0 11.979 0zM7.54 18.21l-1.473-.61c.262.543.714.999 1.314 1.25 1.297.539 2.793-.076 3.332-1.375.263-.63.264-1.319.005-1.949s-.75-1.121-1.377-1.383c-.624-.26-1.29-.249-1.878-.03l1.523.63c.956.4 1.409 1.5 1.009 2.455-.397.957-1.497 1.41-2.454 1.012H7.54zm11.415-9.303c0-1.662-1.353-3.015-3.015-3.015-1.665 0-3.015 1.353-3.015 3.015 0 1.665 1.35 3.015 3.015 3.015 1.663 0 3.015-1.35 3.015-3.015zm-5.273-.005c0-1.252 1.013-2.266 2.265-2.266 1.249 0 2.266 1.014 2.266 2.266 0 1.251-1.017 2.265-2.265 2.265-1.253 0-2.265-1.014-2.265-2.265z"/></svg>`
        },
        Epic: {
            type: 'svg',
            icon: `<svg viewBox="0 0 24 24" fill="#a0a0a0" xmlns="http://www.w3.org/2000/svg"><path d="M3.537 0C2.165 0 1.66.506 1.66 1.879V18.44a4.262 4.262 0 00.02.433c.031.3.037.59.316.92.027.033.311.245.311.245.153.075.258.13.43.2l8.335 3.491c.433.199.614.276.928.27h.002c.314.006.495-.071.928-.27l8.335-3.492c.172-.07.277-.124.43-.2 0 0 .284-.211.311-.243.28-.33.285-.621.316-.92a4.261 4.261 0 00.02-.434V1.879c0-1.373-.506-1.88-1.878-1.88zm13.366 3.11h.68c1.138 0 1.688.553 1.688 1.696v1.88h-1.374v-1.8c0-.369-.17-.54-.523-.54h-.235c-.367 0-.537.17-.537.539v5.81c0 .369.17.54.537.54h.262c.353 0 .523-.171.523-.54V8.619h1.373v2.143c0 1.144-.562 1.71-1.7 1.71h-.694c-1.138 0-1.7-.566-1.7-1.71V4.82c0-1.144.562-1.709 1.7-1.709zm-12.186.08h3.114v1.274H6.117v2.603h1.648v1.275H6.117v2.774h1.74v1.275h-3.14zm3.816 0h2.198c1.138 0 1.7.564 1.7 1.708v2.445c0 1.144-.562 1.71-1.7 1.71h-.799v3.338h-1.4zm4.53 0h1.4v9.201h-1.4zm-3.13 1.235v3.392h.575c.354 0 .523-.171.523-.54V4.965c0-.368-.17-.54-.523-.54zm-3.74 10.147a1.708 1.708 0 01.591.108 1.745 1.745 0 01.49.299l-.452.546a1.247 1.247 0 00-.308-.195.91.91 0 00-.363-.068.658.658 0 00-.28.06.703.703 0 00-.224.163.783.783 0 00-.151.243.799.799 0 00-.056.299v.008a.852.852 0 00.056.31.7.7 0 00.157.245.736.736 0 00.238.16.774.774 0 00.303.058.79.79 0 00.445-.116v-.339h-.548v-.565H7.37v1.255a2.019 2.019 0 01-.524.307 1.789 1.789 0 01-.683.123 1.642 1.642 0 01-.602-.107 1.46 1.46 0 01-.478-.3 1.371 1.371 0 01-.318-.455 1.438 1.438 0 01-.115-.58v-.008a1.426 1.426 0 01.113-.57 1.449 1.449 0 01.312-.46 1.418 1.418 0 01.474-.309 1.58 1.58 0 01.598-.111 1.708 1.708 0 01.045 0zm11.963.008a2.006 2.006 0 01.612.094 1.61 1.61 0 01.507.277l-.386.546a1.562 1.562 0 00-.39-.205 1.178 1.178 0 00-.388-.07.347.347 0 00-.208.052.154.154 0 00-.07.127v.008a.158.158 0 00.022.084.198.198 0 00.076.066.831.831 0 00.147.06c.062.02.14.04.236.061a3.389 3.389 0 01.43.122 1.292 1.292 0 01.328.17.678.678 0 01.207.24.739.739 0 01.071.337v.008a.865.865 0 01-.081.382.82.82 0 01-.229.285 1.032 1.032 0 01-.353.18 1.606 1.606 0 01-.46.061 2.16 2.16 0 01-.71-.116 1.718 1.718 0 01-.593-.346l.43-.514c.277.223.578.335.9.335a.457.457 0 00.236-.05.157.157 0 00.082-.142v-.008a.15.15 0 00-.02-.077.204.204 0 00-.073-.066.753.753 0 00-.143-.062 2.45 2.45 0 00-.233-.062 5.036 5.036 0 01-.413-.113 1.26 1.26 0 01-.331-.16.72.72 0 01-.222-.243.73.73 0 01-.082-.36v-.008a.863.863 0 01.074-.359.794.794 0 01.214-.283 1.007 1.007 0 01.34-.185 1.423 1.423 0 01.448-.066 2.006 2.006 0 01.025 0zm-9.358.025h.742l1.183 2.81h-.825l-.203-.499H8.623l-.198.498h-.81zm2.197.02h.814l.663 1.08.663-1.08h.814v2.79h-.766v-1.602l-.711 1.091h-.016l-.707-1.083v1.593h-.754zm3.469 0h2.235v.658h-1.473v.422h1.334v.61h-1.334v.442h1.493v.658h-2.255zm-5.3.897l-.315.793h.624zm-1.145 5.19h8.014l-4.09 1.348z"/></svg>`
        },
        GOG: {
            type: 'svg',
            icon: `<svg viewBox="0 0 24 24" fill="#8a4fff" xmlns="http://www.w3.org/2000/svg"><path d="M7.15 15.24H4.36a.4.4 0 0 0-.4.4v2c0 .21.18.4.4.4h2.8v1.32h-3.5c-.56 0-1.02-.46-1.02-1.03v-3.39c0-.56.46-1.02 1.03-1.02h3.48v1.32zM8.16 11.54c0 .58-.47 1.05-1.05 1.05H2.63v-1.35h3.78a.4.4 0 0 0 .4-.4V6.39a.4.4 0 0 0-.4-.4H4.39a.4.4 0 0 0-.41.4v2.02c0 .23.18.4.4.4H6v1.35H3.68c-.58 0-1.05-.46-1.05-1.04V5.68c0-.57.47-1.04 1.05-1.04H7.1c.58 0 1.05.47 1.05 1.04v5.86zM21.36 19.36h-1.32v-4.12h-.93a.4.4 0 0 0-.4.4v3.72h-1.33v-4.12h-.93a.4.4 0 0 0-.4.4v3.72h-1.33v-4.42c0-.56.46-1.02 1.03-1.02h5.61v5.44zM21.37 11.54c0 .58-.47 1.05-1.05 1.05h-4.48v-1.35h3.78a.4.4 0 0 0 .4-.4V6.39a.4.4 0 0 0-.4-.4h-2.03a.4.4 0 0 0-.4.4v2.02c0 .23.18.4.4.4h1.62v1.35H16.9c-.58 0-1.05-.46-1.05-1.04V5.68c0-.57.47-1.04 1.05-1.04h3.43c.58 0 1.05.47 1.05 1.04v5.86zM13.72 4.64h-3.44c-.58 0-1.04.47-1.04 1.04v3.44c0 .58.46 1.04 1.04 1.04h3.44c.57 0 1.04-.46 1.04-1.04V5.68c0-.57-.47-1.04-1.04-1.04m-.3 1.75v2.02a.4.4 0 0 1-.4.4h-2.03a.4.4 0 0 1-.4-.4V6.4c0-.22.17-.4.4-.4H13c.23 0 .4.18.4.4zM12.63 13.92H9.24c-.57 0-1.03.46-1.03 1.02v3.39c0 .57.46 1.03 1.03 1.03h3.39c.57 0 1.03-.46 1.03-1.03v-3.39c0-.56-.46-1.02-1.03-1.02m-.3 1.72v2a.4.4 0 0 1-.4.4v-.01H9.94a.4.4 0 0 1-.4-.4v-1.99c0-.22.18-.4.4-.4h2c.22 0 .4.18.4.4zM23.49 1.1a1.74 1.74 0 0 0-1.24-.52H1.75A1.74 1.74 0 0 0 0 2.33v19.34a1.74 1.74 0 0 0 1.75 1.75h20.5A1.74 1.74 0 0 0 24 21.67V2.33c0-.48-.2-.92-.51-1.24m0 20.58a1.23 1.23 0 0 1-1.24 1.24H1.75A1.23 1.23 0 0 1 .5 21.67V2.33a1.23 1.23 0 0 1 1.24-1.24h20.5a1.24 1.24 0 0 1 1.24 1.24v19.34z"/></svg>`
        },
        Riot: {
            type: 'svg',
            icon: `<svg viewBox="0 0 24 24" fill="#eb0029" xmlns="http://www.w3.org/2000/svg"><path d="M13.458.86 0 7.093l3.353 12.761 2.552-.313-.701-8.024.838-.373 1.447 8.202 4.361-.535-.775-8.857.83-.37 1.591 9.025 4.412-.542-.849-9.708.84-.374 1.74 9.87L24 17.318V3.5Zm.316 19.356.222 1.256L24 23.14v-4.18l-10.22 1.256Z"/></svg>`
        },
        Xbox: {
            type: 'svg',
            icon: `<svg viewBox="0 0 24 24" fill="#107C10" xmlns="http://www.w3.org/2000/svg"><path d="M4.102 21.033C6.211 22.881 8.977 24 12 24c3.026 0 5.789-1.119 7.902-2.967 1.877-1.912-4.316-8.709-7.902-11.417-3.582 2.708-9.779 9.505-7.898 11.417zm11.16-14.406c2.5 2.961 7.484 10.313 6.076 12.912C23.002 17.48 24 14.861 24 12.004c0-3.34-1.365-6.362-3.57-8.536 0 0-.027-.022-.082-.042-.063-.022-.152-.045-.281-.045-.592 0-1.985.434-4.805 3.246zM3.654 3.426c-.057.02-.082.041-.086.042C1.365 5.642 0 8.664 0 12.004c0 2.854.998 5.473 2.661 7.533-1.401-2.605 3.579-9.951 6.08-12.91-2.82-2.813-4.216-3.245-4.806-3.245-.131 0-.223.021-.281.046v-.002zM12 3.551S9.055 1.828 6.755 1.746c-.903-.033-1.454.295-1.521.339C7.379.646 9.659 0 11.984 0H12c2.334 0 4.605.646 6.766 2.085-.068-.046-.615-.372-1.52-.339C14.946 1.828 12 3.545 12 3.545v.006z"/></svg>`
        },
        Folder: {
            type: 'svg',
            icon: `<svg viewBox="0 0 24 24" fill="#f0a500" xmlns="http://www.w3.org/2000/svg"><path d="M10.4 4l2 2h8a2 2 0 0 1 2 2v10a2 2 0 0 1-2 2H3a2 2 0 0 1-2-2V6c0-1.1.9-2 2-2h5.4z"/></svg>`
        },
        Windows: {
            type: 'svg',
            icon: `<svg viewBox="0 0 88 88" fill="#0078d4" xmlns="http://www.w3.org/2000/svg"><path d="M0 12.4 35.7 7.6V42H0zm40.3-5.5L88 0v42H40.3zM0 46h35.7v34.4L0 75.6zm40.3.1H88V88L40.3 81.4z"/></svg>`
        },
        Emulador: {
            type: 'svg',
            icon: `<svg viewBox="0 0 24 24" fill="none" stroke="#8da2ff" stroke-width="1.8" xmlns="http://www.w3.org/2000/svg"><path d="M7.5 8h9a4.5 4.5 0 0 1 4.2 2.9l1.1 3a3.1 3.1 0 0 1-5 3.4l-1.5-1.4H8.7l-1.5 1.4a3.1 3.1 0 0 1-5-3.4l1.1-3A4.5 4.5 0 0 1 7.5 8Z"/><path d="M7 11v4M5 13h4M16.5 12.5h.01M19 14.5h.01"/></svg>`
        },
    };

    const FILTER_SOURCES = {
        all: null,
        Steam: ['Steam'],
        Epic: ['Epic'],
        GOG: ['GOG'],
        Riot: ['Riot'],
        Xbox: ['Xbox'],
        Windows: ['Windows', 'Folder'],
        Emulador: ['Emulador'],
    };

    const SCAN_LIBS = ['Steam', 'Epic', 'GOG', 'Riot', 'Xbox', 'Windows', 'Folder'];
    // ── ANTI-WEB FIXES (Impede bordas brancas e força Loading na GPU corretamente) ───────────
    (function applyAntiWebFixes() {
        const s = document.createElement('style');
        s.textContent = `
            /* 1. Elimina as bordas nativas do navegador em imagens vazias/carregando */
            img { 
                border: none !important; 
                outline: none !important; 
                color: transparent !important; 
                -webkit-user-drag: none; 
            }
            img:not([src]), img[src=""] { 
                visibility: hidden !important; 
            }

            /* 2. Joga a tela de Loading para a GPU (Placa de vídeo) SEM quebrar os giros */
            #systemLoadingOverlay, 
            #globalLoadingOverlay {
                will-change: opacity;
            }
        
            /* Apenas avisa o navegador para processar o giro separadamente, sem travar o eixo */
            .vb-ring, 
            .vb-ring-wrap {
                will-change: transform;
            }
        `;
        document.head.appendChild(s);
    })();
    // 🔹 INJEÇÃO DA FOTO DE PERFIL NO CANTO SUPERIOR ESQUERDO
    (function injectTopProfile() {
        const cluster = document.createElement('div');
        cluster.id = 'doorpiTopCluster';
        cluster.className = 'doorpi-top-cluster';

        const btn = document.createElement('button');
        btn.id = 'btnTopProfile';
        btn.className = 'top-profile-btn';
        btn.tabIndex = 0;
        btn.innerHTML = `
            <span class="top-quick-menu-cue" aria-hidden="true">
                <svg viewBox="0 0 24 24" fill="none" stroke="currentColor">
                    <path d="M5 7h14" stroke-linecap="round"/>
                    <path d="M5 12h14" stroke-linecap="round"/>
                    <path d="M5 17h14" stroke-linecap="round"/>
                </svg>
                <span class="top-quick-menu-label">MENU</span>
            </span>
            <div class="doorpi-avatar"></div>
            <span class="top-profile-name"></span>`;
        cluster.appendChild(btn);
        document.body.appendChild(cluster);

        btn.addEventListener('click', () => {
            postToHost({ action: 'requestUsers' });
        });

        const fallbackUserIcon = `
            <svg viewBox="0 0 24 24" fill="none" aria-hidden="true">
                <circle cx="12" cy="8.2" r="3.6" stroke="currentColor" stroke-width="1.8"/>
                <path d="M5.8 19.2c1-3.2 3.2-5 6.2-5s5.2 1.8 6.2 5" stroke="currentColor" stroke-width="1.8" stroke-linecap="round"/>
            </svg>`;

        function truncateTopProfileName(value, maxLength = 22) {
            const text = String(value || '').trim();
            if (text.length <= maxLength) return text;
            return text.slice(0, Math.max(0, maxLength - 1)).trimEnd() + '…';
        }

        function applyTopProfileUser(user) {
            const u = user || window._doorpiProfile || {};
            const avatar = btn.querySelector('.doorpi-avatar');
            const name = btn.querySelector('.top-profile-name');
            const photo = u.AvatarFromGame && u.GameAvatarUrl || u.PhotoBase64 || u.PhotoSourceUrl;
            if (avatar) {
                avatar.innerHTML = photo
                    ? (window._doorpiProfilePhotoMarkup?.(u) || `<img src="${_normalizeUserPhotoSrc(photo)}" />`)
                    : (u?.Name ? u.Name.charAt(0).toUpperCase() : '•');
            }
            if (avatar && !photo) avatar.innerHTML = fallbackUserIcon;
            if (name) {
                const fullName = u?.Name ?? '';
                name.textContent = truncateTopProfileName(fullName);
                name.title = fullName;
            }
            btn.classList.add('is-loaded');
        }

        window._doorpiTopCluster = cluster;
        window._applyDoorpiTopProfile = applyTopProfileUser;
        requestAnimationFrame(() => applyTopProfileUser(window._doorpiProfile));

        function isCleanHomeTopState() {
            const body = document.body;
            const launchOverlay = document.getElementById('gameLaunchOverlay');
            const userPicker = document.getElementById('doorpiUserPicker');
            const userPickerOpen = body.classList.contains('user-picker-open') ||
                !!(userPicker && userPicker.style.display !== 'none' && userPicker.offsetWidth > 0 && userPicker.offsetHeight > 0);

            if (!window._doorpiUserSessionReady) return false;
            if (userPickerOpen) return false;
            if (window._userSwitching || window.isDoorpiSessionTransitionActive?.()) return false;
            if (window.DoorpiIntro?.isRunning?.()) return false;
            if (window.isGlobalLoading) return false;
            if (window.isModalOpen || window.isSetupOpen || window._vkbIsOpen) return false;
            // Uma sessao minimizada continua viva para preservar processo e audio,
            // mas nao deve esconder nem bloquear os controles globais da Home.
            if (window.isMediaAppActive) return false;
            if (window.isDoorpiUpdatePromptOpen?.()) return false;
            if (window.isDoorpiOverlayOpen?.()) return false;
            if (window.isNavMenuOpen || ['opening', 'closing'].includes(window._navMenuPhase || 'closed')) return false;
            if (window.DoorpiQuickPanel?.isOpen?.()) return false;
            if (typeof isCtxMenuOpen !== 'undefined' && isCtxMenuOpen) return false;
            if (typeof isEditModalOpen !== 'undefined' && isEditModalOpen) return false;
            if (launchOverlay && launchOverlay.classList.contains('visible')) return false;
            if (body.classList.contains('nav-menu-active') ||
                body.classList.contains('nav-menu-closing') ||
                body.classList.contains('setup-active') ||
                body.classList.contains('quick-panel-open') ||
                body.classList.contains('quick-menu-unavailable') ||
                body.classList.contains('doorpi-session-transition')) return false;

            return true;
        }

        window.isDoorpiStableHomeState = isCleanHomeTopState;

        function updateTopClusterVisibility() {
            document.body.classList.toggle('doorpi-home-top-visible', isCleanHomeTopState());
        }

        window.updateDoorpiTopClusterVisibility = updateTopClusterVisibility;
        new MutationObserver(updateTopClusterVisibility).observe(document.body, {
            attributes: true,
            attributeFilter: ['class']
        });
        window.addEventListener('message', () => setTimeout(updateTopClusterVisibility, 0));
        window.addEventListener('focus', () => setTimeout(updateTopClusterVisibility, 0));
        document.addEventListener('visibilitychange', () => setTimeout(updateTopClusterVisibility, 0));
        setInterval(updateTopClusterVisibility, 300);
        requestAnimationFrame(updateTopClusterVisibility);

        const s = document.createElement('style');
        s.textContent = `
            .doorpi-top-cluster {
                position: fixed;
                top: clamp(18px, 2.55vh, 36px);
                left: clamp(26px, 2.85vw, 68px);
                display: flex;
                align-items: center;
                gap: clamp(10px, .95vw, 18px);
                z-index: 17000;
                opacity: 0;
                pointer-events: none;
                transform: translateY(-6px);
                transition: opacity 0.16s ease, transform 0.16s ease;
            }
            body.doorpi-home-top-visible .doorpi-top-cluster {
                opacity: 1;
                pointer-events: auto;
                transform: translateY(0);
            }
            .top-profile-btn {
                position: relative;
                display: flex;
                align-items: center;
                gap: 10px;
                background: none;
                border: none;
                cursor: pointer;
                outline: none;
                padding: 0;
                opacity: 0;
                transform: translateX(-15px) scale(0.95);
                transition: opacity 0.22s cubic-bezier(0.2, 0.8, 0.2, 1), transform 0.22s cubic-bezier(0.2, 0.8, 0.2, 1);
            }
            .top-profile-btn.is-loaded {
                opacity: 1;
                transform: translateX(0) scale(1);
            }
            .top-quick-menu-cue {
                display: inline-flex;
                align-items: center;
                justify-content: center;
                width: 42px;
                height: 42px;
                padding: 0;
                border-radius: 0;
                border: 0;
                border-left: 1px solid rgba(255,255,255,.32);
                background: transparent;
                color: rgba(255,255,255,.94);
                filter: none;
                transition: width .18s ease, padding .18s ease, background .18s ease, border-color .18s ease;
            }
            .top-quick-menu-cue svg {
                width: 22px;
                height: 22px;
                stroke-width: 1.95;
                filter: drop-shadow(0 1px 1px rgba(0,0,0,.72));
            }
            .top-quick-menu-label {
                display: none;
                font-size: 17px;
                font-weight: 600;
                letter-spacing: 0;
                color: rgba(255,255,255,.88);
                white-space: nowrap;
            }
            body.quick-panel-open .top-profile-btn {
                pointer-events: none;
            }
            .top-profile-btn.nav-menu-hidden {
                opacity: 0 !important;
                pointer-events: none;
                transition: opacity 0.12s ease !important;
            }
            body.quick-panel-open .top-quick-menu-cue {
                width: auto;
                padding: 0 12px 0 9px;
                gap: 10px;
                background: transparent;
                border-left-color: rgba(255,255,255,.72);
                filter: none;
            }
            body.quick-panel-open .top-quick-menu-label {
                display: inline;
            }
            body.quick-panel-open .top-profile-btn .doorpi-avatar,
            body.quick-panel-open .top-profile-name {
                opacity: 0;
            }
            .top-profile-btn .doorpi-avatar {
                width: clamp(54px, 3.9vw, 76px);
                height: clamp(54px, 3.9vw, 76px);
                margin-left: clamp(10px, 1.35vw, 28px);
                border-radius: 50%;
                background: rgb(255 255 255 / 0%);
                border: 1px solid rgba(255,255,255,0.28);
                display: flex;
                align-items: center;
                justify-content: center;
                overflow: hidden;
                flex-shrink: 0;
                transition: transform 0.2s, border-color 0.2s, box-shadow 0.2s;
            }
            .top-profile-btn:focus .doorpi-avatar, .top-profile-btn.nav-focused-el .doorpi-avatar, .top-profile-btn:hover .doorpi-avatar {
                transform: scale(1.045);
                border-color: #fff;
                box-shadow: 0 0 0 3px #181d2e, 0 0 0 5px var(--doorpi-shell-focus, #f0efff);
            }
            .top-profile-btn img { width: 100%; height: 100%; object-fit: cover; }
            .top-profile-btn .doorpi-avatar svg { width: 54%; height: 54%; color: rgba(255,255,255,.76); }
            .top-profile-name {
                display: inline-block;
                max-width: clamp(160px, 14vw, 300px);
                overflow: hidden;
                text-overflow: ellipsis;
                font-size: clamp(18px, 1.2vw, 24px);
                font-weight: 540;
                color: rgba(255,255,255,0.90);
                white-space: nowrap;
                filter: none;
                text-shadow:
                    0 1px 2px rgba(0,0,0,.58),
                    0 0 1px rgba(0,0,0,.40);
            }

`;
        document.head.appendChild(s);
    })();

    window.DoorpiNotifications = (() => {
        const items = new Map();
        const toastQueue = [];
        const updateDismissalKeys = {
            'doorpi-system-update': 'doorpi.notifications.dismissedSystemUpdate',
            'windows-update': 'doorpi.notifications.dismissedWindowsUpdate',
        };
        const activeUpdateTargets = new Map();
        let isOpen = false;
        let toastTimer = 0;
        let activeToastTimer = 0;

        function esc(value) {
            return String(value ?? '')
                .replace(/&/g, '&amp;')
                .replace(/</g, '&lt;')
                .replace(/>/g, '&gt;')
                .replace(/"/g, '&quot;')
                .replace(/'/g, '&#39;');
        }

        function iconSvg() {
            return `<svg viewBox="0 0 24 24" aria-hidden="true" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round">
                <path d="M18 8a6 6 0 0 0-12 0c0 7-3 7-3 9h18c0-2-3-2-3-9"/>
                <path d="M10 21h4"/>
            </svg>`;
        }

        function isHomeReady() {
            if (!window._doorpiUserSessionReady) return false;
            if (document.body.classList.contains('user-picker-open')) return false;
            if (window.isModalOpen || window.isSetupOpen || window._vkbIsOpen) return false;
            if (window.isNavMenuOpen || ['opening', 'closing'].includes(window._navMenuPhase || 'closed')) return false;
            if (window.isDoorpiOverlayOpen?.()) return false;
            if (window.isGlobalLoading || window.isDoorpiSessionTransitionActive?.()) return false;
            return true;
        }

        function isForCurrentProfile(notification) {
            const profileId = String(notification?.profileId || '').trim().toLowerCase();
            if (!profileId) return true;
            const currentId = String(window._doorpiCurrentUserId || '').trim().toLowerCase();
            return !!currentId && profileId === currentId;
        }

        function ensureRoot() {
            let root = document.getElementById('doorpiNotificationCenter');
            if (root) return root;

            root = document.createElement('div');
            root.id = 'doorpiNotificationCenter';
            root.className = 'doorpi-notification-center is-visible';
            root.innerHTML = `
                <button id="doorpiNotificationButton" class="doorpi-notification-button" type="button" tabindex="0" title="${esc(t('notificationsTitle'))}">
                    <span class="doorpi-notification-icon">${iconSvg()}</span>
                    <span id="doorpiNotificationCount" class="doorpi-notification-count"></span>
                </button>
                <div id="doorpiNotificationToast" class="doorpi-notification-toast"></div>
                <div id="doorpiNotificationPanel" class="doorpi-notification-panel" role="dialog" aria-label="${esc(t('notificationsTitle'))}">
                    <div class="doorpi-notification-panel-title">${esc(t('notificationsTitle'))}</div>
                    <div id="doorpiNotificationList" class="doorpi-notification-list"></div>
                </div>
            `;

            const cluster = document.getElementById('doorpiTopCluster') || window._doorpiTopCluster;
            const profile = document.getElementById('btnTopProfile');
            if (cluster) cluster.appendChild(root);
            else if (profile && profile.parentNode) profile.insertAdjacentElement('afterend', root);
            else document.body.appendChild(root);

            const button = root.querySelector('#doorpiNotificationButton');
            button?.addEventListener('click', toggle);
            button?.addEventListener('keydown', (e) => {
                if (e.key !== 'Enter' && e.key !== ' ') return;
                e.preventDefault();
                e.stopPropagation();
                toggle();
            });

            root.addEventListener('click', (e) => {
                const dismissButton = e.target?.closest?.('[data-notification-close]');
                if (dismissButton) {
                    e.preventDefault();
                    e.stopPropagation();
                    remove(dismissButton.dataset.notificationClose || '');
                    return;
                }

                const row = e.target?.closest?.('.doorpi-notification-item');
                if (row?.dataset.action === 'doorpi-update') {
                    window.DoorpiUpdatePrompt?.show?.();
                } else if (row?.dataset.action === 'windows-update') {
                    window.DoorpiQuickPanel?.open?.('updates');
                } else if (row?.dataset.action === 'extensions') {
                    close({ restoreFocus: false });
                    window.openExtensionsManager?.();
                } else if (row?.dataset.action === 'profile-sync-conflict') {
                    close();
                    postToHost?.({
                        action: 'profileSyncNow',
                        profileId: row.dataset.profileId || window._doorpiCurrentUserId || ''
                    });
                }
            });

            root.addEventListener('keydown', (e) => {
                if (e.key === 'Escape' || e.key === 'Backspace') {
                    if (isOpen) {
                        e.preventDefault();
                        e.stopPropagation();
                        close();
                    }
                    return;
                }

                const closeBtn = e.target?.closest?.('[data-notification-close]');
                if (!closeBtn || (e.key !== 'Enter' && e.key !== ' ')) return;
                e.preventDefault();
                e.stopPropagation();
                remove(closeBtn.dataset.notificationClose || '');
            });

            document.addEventListener('pointerdown', (e) => {
                if (!isOpen || root.contains(e.target)) return;
                close();
            }, true);

            document.addEventListener('keydown', (e) => {
                if (!isOpen) return;
                if (e.key !== 'Escape' && e.key !== 'Backspace') return;
                e.preventDefault();
                e.stopImmediatePropagation();
                close();
            }, true);

            injectStyles();
            render();
            return root;
        }

        function injectStyles() {
            if (document.getElementById('doorpi-notification-styles')) return;
            const style = document.createElement('style');
            style.id = 'doorpi-notification-styles';
            style.textContent = `
                .doorpi-notification-center {
                    position: relative;
                    z-index: 1;
                    display: flex;
                    align-items: center;
                    gap: 8px;
                    opacity: 1;
                    visibility: visible;
                    pointer-events: auto;
                    transform: translateY(0);
                    transition: opacity .22s ease, transform .22s ease;
                }
                .doorpi-notification-center.is-visible {
                    opacity: 1;
                    pointer-events: auto;
                    transform: translateY(0);
                }
                body.nav-menu-active .doorpi-notification-center,
                body.nav-menu-closing .doorpi-notification-center,
                body.quick-panel-open .doorpi-notification-center,
            body.user-picker-open .doorpi-notification-center,
            body.setup-active .doorpi-notification-center,
                body:not(.doorpi-home-top-visible) .doorpi-notification-center {
                    opacity: 0 !important;
                    visibility: hidden !important;
                    pointer-events: none !important;
                }
                .doorpi-notification-button {
                    position: relative;
                    width: 36px;
                    height: 36px;
                    border-radius: 50%;
                    border: 1px solid rgba(255,255,255,.18);
                    background: transparent;
                    color: rgba(255,255,255,.90);
                    display: grid;
                    place-items: center;
                    box-shadow: none;
                    backdrop-filter: none;
                    outline: none;
                    cursor: pointer;
                }
                .doorpi-notification-button:focus,
                .doorpi-notification-button:hover {
                    color: #fff;
                    border-color: rgba(255,255,255,.62);
                }
                .doorpi-notification-icon svg {
                    width: 18px;
                    height: 18px;
                    filter: drop-shadow(0 1px 1px rgba(0,0,0,.72));
                }
                .doorpi-notification-count {
                    position: absolute;
                    right: -4px;
                    top: -4px;
                    min-width: 19px;
                    height: 19px;
                    padding: 0 5px;
                    border-radius: 999px;
                    display: none;
                    align-items: center;
                    justify-content: center;
                    background: rgba(255,255,255,.9);
                    color: #fff;
                    color: #080912;
                    font-size: 11px;
                    font-weight: 800;
                    line-height: 1;
                    box-shadow: 0 0 14px rgba(255,255,255,.24);
                }
                .doorpi-notification-count.is-visible { display: flex; }
                .doorpi-notification-toast {
                    max-width: min(460px, 42vw);
                    padding: 11px 14px;
                    border-radius: 6px;
                    border: 1px solid rgba(255,255,255,.10);
                    background: rgba(8, 10, 18, .76);
                    color: rgba(255,255,255,.88);
                    font-size: 14px;
                    font-weight: 650;
                    box-shadow: 0 16px 42px rgba(0,0,0,.36);
                    backdrop-filter: blur(18px);
                    opacity: 0;
                    transform: translateX(10px);
                    pointer-events: none;
                    transition: opacity .2s ease, transform .2s ease;
                    white-space: nowrap;
                    overflow: hidden;
                    text-overflow: ellipsis;
                }
                .doorpi-notification-toast.is-visible {
                    opacity: 1;
                    transform: translateX(0);
                }
                .doorpi-notification-panel {
                    position: absolute;
                    top: calc(100% + 12px);
                    left: 0;
                    width: clamp(480px, 31vw, 660px);
                    max-width: 86vw;
                    max-height: min(620px, 68vh);
                    overflow: hidden;
                    display: none;
                    border: 1px solid rgba(255,255,255,.16);
                    border-radius: 10px;
                    background: rgba(8, 10, 18, .94);
                    box-shadow: 0 28px 72px rgba(0,0,0,.52);
                    backdrop-filter: blur(22px);
                    color: #fff;
                }
                .doorpi-notification-center.is-open .doorpi-notification-panel { display: block; }
                .doorpi-notification-panel-title {
                    padding: 20px 22px 15px;
                    border-bottom: 1px solid rgba(255,255,255,.09);
                    font-size: clamp(12px, .72vw, 14px);
                    font-weight: 760;
                    text-transform: uppercase;
                    letter-spacing: .11em;
                    color: rgba(255,255,255,.62);
                }
                .doorpi-notification-list {
                    display: grid;
                    max-height: calc(min(620px, 68vh) - 58px);
                    overflow: auto;
                    overscroll-behavior: contain;
                }
                .doorpi-notification-item {
                    display: grid;
                    grid-template-columns: 1fr auto;
                    align-items: center;
                    gap: clamp(16px, 1.15vw, 22px);
                    min-height: clamp(82px, 8.5vh, 112px);
                    padding: clamp(16px, 1.35vw, 22px);
                    border: 0;
                    border-bottom: 1px solid rgba(255,255,255,.075);
                    background: transparent;
                    color: inherit;
                    text-align: left;
                    cursor: pointer;
                    outline: none;
                    transition: background .16s ease, box-shadow .16s ease, transform .16s ease;
                }
                .doorpi-notification-item:last-child { border-bottom: 0; }
                .doorpi-notification-item:focus,
                .doorpi-notification-item:hover {
                    background: rgba(255,255,255,.115);
                    box-shadow: inset 3px 0 0 rgba(255,255,255,.92), inset 0 0 0 1px rgba(255,255,255,.18);
                }
                .doorpi-notification-title {
                    display: block;
                    font-size: clamp(15px, .9vw, 18px);
                    font-weight: 680;
                    line-height: 1.25;
                    color: rgba(255,255,255,.94);
                }
                .doorpi-notification-message {
                    display: block;
                    margin-top: 6px;
                    font-size: clamp(13px, .77vw, 15px);
                    line-height: 1.46;
                    color: rgba(255,255,255,.66);
                }
                .doorpi-notification-close {
                    width: clamp(32px, 2vw, 38px);
                    height: clamp(32px, 2vw, 38px);
                    display: inline-flex;
                    align-items: center;
                    justify-content: center;
                    box-sizing: border-box;
                    padding: 0;
                    border-radius: 50%;
                    border: 1px solid rgba(255,255,255,.12);
                    background: rgba(255,255,255,.05);
                    color: rgba(255,255,255,.72);
                    font-size: 18px;
                    line-height: 1;
                    text-align: center;
                    cursor: pointer;
                }
                .doorpi-notification-close:focus,
                .doorpi-notification-close:hover {
                    outline: none;
                    color: #fff;
                    border-color: #fff;
                    background: rgba(255,255,255,.14);
                    box-shadow: 0 0 0 3px rgba(255,255,255,.14);
                }
                .doorpi-notification-empty {
                    padding: 28px 22px;
                    color: rgba(255,255,255,.48);
                    font-size: 14px;
                }

                @media (max-width: 720px) {
                    .doorpi-notification-panel { width: min(430px, 88vw); }
                    .doorpi-notification-item { min-height: 74px; }
                }
            `;
            document.head.appendChild(style);
        }

        function pendingCount() {
            return Array.from(items.values()).filter(n => isForCurrentProfile(n) && (!n.read || n.persistent)).length;
        }

        function render() {
            const root = ensureRoot();
            const countEl = root.querySelector('#doorpiNotificationCount');
            const list = root.querySelector('#doorpiNotificationList');
            const count = pendingCount();
            root.classList.add('is-visible');
            if (countEl) {
                countEl.textContent = String(Math.min(count, 99));
                countEl.classList.toggle('is-visible', count > 0);
            }
            if (list) {
                const rows = Array.from(items.values())
                    .filter(isForCurrentProfile)
                    .sort((a, b) => (b.createdAt || 0) - (a.createdAt || 0));
                list.innerHTML = rows.length
                    ? rows.map(n => `
                        <button class="doorpi-notification-item" type="button" tabindex="0" data-notification-id="${esc(n.id)}" data-action="${esc(n.action || '')}" data-profile-id="${esc(n.profileId || '')}">
                            <span>
                                <span class="doorpi-notification-title">${esc(n.title)}</span>
                                <span class="doorpi-notification-message">${esc(n.message)}</span>
                            </span>
                            <span class="doorpi-notification-close" role="button" tabindex="0" data-notification-close="${esc(n.id)}" aria-label="${esc(t('notificationsDismiss'))}">&times;</span>
                        </button>
                    `).join('')
                    : `<div class="doorpi-notification-empty">${esc(t('notificationsEmpty'))}</div>`;
            }
        }

        function showToast(notification) {
            const root = ensureRoot();
            const toast = root.querySelector('#doorpiNotificationToast');
            if (!toast || !notification?.message) return;
            toast.textContent = notification.toast || notification.message;
            toast.classList.add('is-visible');
            clearTimeout(activeToastTimer);
            activeToastTimer = setTimeout(() => {
                toast.classList.remove('is-visible');
                activeToastTimer = setTimeout(processToastQueue, 260);
            }, 4300);
        }

        function processToastQueue() {
            if (!toastQueue.length) return;
            if (!isHomeReady()) {
                scheduleToast();
                return;
            }
            const index = toastQueue.findIndex(isForCurrentProfile);
            if (index < 0) return;
            showToast(toastQueue.splice(index, 1)[0]);
        }

        function scheduleToast() {
            clearTimeout(toastTimer);
            toastTimer = setTimeout(processToastQueue, isHomeReady() ? 120 : 1200);
        }

        function upsert(notification = {}) {
            if (!notification.id) return;
            const existing = items.get(notification.id);
            const next = {
                ...existing,
                ...notification,
                title: notification.title || existing?.title || t('notificationsTitle'),
                message: notification.message || existing?.message || '',
                createdAt: existing?.createdAt || Date.now(),
                read: notification.read ?? existing?.read ?? false,
                persistent: !!(notification.persistent ?? existing?.persistent),
            };
            items.set(next.id, next);
            render();
            if (!existing && next.message) {
                toastQueue.push(next);
                scheduleToast();
            }
        }

        function readDismissedUpdateTarget(id) {
            const key = updateDismissalKeys[id];
            if (!key) return '';
            try { return localStorage.getItem(key) || ''; }
            catch { return ''; }
        }

        function rememberDismissedUpdateTarget(id) {
            const key = updateDismissalKeys[id];
            const target = activeUpdateTargets.get(id) || '';
            if (!key || !target) return;
            try { localStorage.setItem(key, target); }
            catch { }
        }

        function remove(id, options = {}) {
            if (!id) return;
            if (options.rememberDismissal !== false) rememberDismissedUpdateTarget(id);
            items.delete(id);
            for (let i = toastQueue.length - 1; i >= 0; i--) {
                if (toastQueue[i]?.id === id) toastQueue.splice(i, 1);
            }
            render();
        }

        function open() {
            const root = ensureRoot();
            isOpen = true;
            root.classList.add('is-open');
            items.forEach(n => {
                if (isForCurrentProfile(n) && !n.persistent) n.read = true;
            });
            render();
            requestAnimationFrame(() => {
                root.querySelector('#doorpiNotificationList .doorpi-notification-item')?.focus?.({ preventScroll: true });
            });
        }

        function close(options = {}) {
            const root = ensureRoot();
            const restoreButtonFocus = root.querySelector('#doorpiNotificationPanel')?.contains(document.activeElement);
            isOpen = false;
            root.classList.remove('is-open');
            Array.from(items.values()).forEach(n => {
                if (isForCurrentProfile(n) && !n.persistent && n.read) items.delete(n.id);
            });
            render();
            if (restoreButtonFocus && options.restoreFocus !== false) {
                requestAnimationFrame(() => root.querySelector('#doorpiNotificationButton')?.focus?.({ preventScroll: true }));
            }
        }

        function toggle() {
            if (isOpen) close();
            else open();
        }

        function setSystemUpdateStatus(status = {}) {
            const hasUpdate = !!(status.doorpiUpdateAvailable || status.updaterUpdateAvailable);
            if (!hasUpdate) {
                activeUpdateTargets.delete('doorpi-system-update');
                remove('doorpi-system-update', { rememberDismissal: false });
                return;
            }
            const target = [
                status.doorpiUpdateAvailable ? (status.remoteDoorpiVersion || 'doorpi') : '',
                status.updaterUpdateAvailable ? (status.remoteUpdaterVersion || 'updater') : '',
            ].join('|');
            activeUpdateTargets.set('doorpi-system-update', target);
            if (readDismissedUpdateTarget('doorpi-system-update') === target) {
                remove('doorpi-system-update', { rememberDismissal: false });
                return;
            }
            const parts = [];
            if (status.doorpiUpdateAvailable) parts.push('Doorpi');
            if (status.updaterUpdateAvailable) parts.push(t('updatePromptSystemComponents'));
            upsert({
                id: 'doorpi-system-update',
                title: t('updatePromptInitialTitle'),
                message: t('updatePromptTitle', parts.join(' + ') || 'Doorpi'),
                toast: t('updateBadgeAvailableTitle'),
                persistent: true,
                action: 'doorpi-update',
            });
        }

        function setWindowsUpdateStatus(status = {}) {
            const updates = Array.isArray(status.updates) ? status.updates : [];
            const hasUpdate = !!status.rebootRequired || updates.length > 0;
            if (!hasUpdate) {
                activeUpdateTargets.delete('windows-update');
                remove('windows-update', { rememberDismissal: false });
                return;
            }
            const updateTargets = updates
                .map(update => `${update.updateId || update.title || 'update'}:${update.revisionNumber || 0}`)
                .sort();
            const resultTargets = (Array.isArray(status.packageResults) ? status.packageResults : [])
                .map(result => result.updateId || result.title || '')
                .filter(Boolean)
                .sort();
            const target = [
                status.rebootRequired ? 'reboot' : 'updates',
                ...(updateTargets.length ? updateTargets : resultTargets),
                (!updateTargets.length && !resultTargets.length) ? (status.lastCheckedAt || status.lastInstallPhase || 'windows') : '',
            ].join('|');
            activeUpdateTargets.set('windows-update', target);
            if (readDismissedUpdateTarget('windows-update') === target) {
                remove('windows-update', { rememberDismissal: false });
                return;
            }
            upsert({
                id: 'windows-update',
                title: status.rebootRequired ? t('windowsUpdateRestartTitle') : t('windowsUpdateFoundTitle'),
                message: updates.length ? t('windowsUpdatePackages', updates.length) : t('windowsRestartDesc'),
                toast: status.rebootRequired ? t('windowsUpdateRestartTitle') : t('windowsUpdateFoundTitle'),
                persistent: true,
                action: 'windows-update',
            });
        }

        function setExtensionUpdates(updates = {}) {
            const count = Object.keys(updates || {}).length;
            if (!count) {
                remove('extension-updates');
                return;
            }
            upsert({
                id: 'extension-updates',
                title: t('notificationsExtensionUpdateTitle'),
                message: t('notificationsExtensionUpdateMessage', count),
                toast: t('notificationsExtensionUpdateTitle'),
                persistent: true,
                action: 'extensions',
            });
        }

        function notifySteamGridDownloadFailure() {
            upsert({
                id: 'steamgrid-download-failed',
                title: t('notificationsSteamGridDownloadTitle'),
                message: t('notificationsSteamGridDownloadMessage'),
                toast: t('notificationsSteamGridDownloadMessage'),
                persistent: false,
            });
        }

        function notifySteamGridNotFound(name) {
            const safeName = String(name || '').trim();
            upsert({
                id: `steamgrid-not-found-${safeName.toLowerCase()}`,
                title: t('notificationsSteamGridNotFoundTitle'),
                message: t('notificationsSteamGridNotFoundMessage', safeName || t('genericGameName')),
                persistent: false,
            });
        }

        window.addEventListener('message', (event) => {
            const data = event.data;
            const type = typeof data === 'string' ? data : data?.type;
            if (type === 'currentUserUpdated' || type === 'userSwitchComplete') {
                setTimeout(() => {
                    render();
                    scheduleToast();
                }, 250);
            }
        });

        window.isDoorpiNotificationCenterOpen = () => isOpen;

        return {
            upsert,
            remove,
            open,
            close,
            toggle,
            render,
            setSystemUpdateStatus,
            setWindowsUpdateStatus,
            setExtensionUpdates,
            notifySteamGridDownloadFailure,
            notifySteamGridNotFound,
        };
    })();

    (function initSystemUpdatePrompt() {
        const DISMISSED_KEY = 'doorpi.updatePrompt.dismissedTarget';
        let latestStatus = null;
        let retryTimer = 0;
        let isVisible = false;

        function esc(value) {
            return String(value ?? '')
                .replace(/&/g, '&amp;')
                .replace(/</g, '&lt;')
                .replace(/>/g, '&gt;')
                .replace(/"/g, '&quot;')
                .replace(/'/g, '&#39;');
        }

        function hasUpdate(status) {
            return !!(status && (status.doorpiUpdateAvailable || status.updaterUpdateAvailable));
        }

        function targetKey(status) {
            if (!hasUpdate(status)) return '';
            const doorpi = status.remoteDoorpiVersion || status.localDoorpiVersion || '';
            const updater = status.remoteUpdaterVersion || status.localUpdaterVersion || '';
            return `${doorpi}|${updater}|${status.doorpiUpdateAvailable ? 'doorpi' : ''}|${status.updaterUpdateAvailable ? 'updater' : ''}`;
        }

        function dismissedTarget() {
            try { return localStorage.getItem(DISMISSED_KEY) || ''; }
            catch { return ''; }
        }

        function dismissCurrentTarget() {
            const key = targetKey(latestStatus);
            if (!key) return;
            try { localStorage.setItem(DISMISSED_KEY, key); }
            catch { }
        }

        function clearDismissalIfResolved(status) {
            if (hasUpdate(status)) return;
            if (status?.status !== 'up-to-date') return;
            try { localStorage.removeItem(DISMISSED_KEY); }
            catch { }
        }

        function isLaunchOverlayVisible() {
            const overlay = document.getElementById('gameLaunchOverlay');
            return !!(overlay && overlay.classList.contains('visible'));
        }

        function hasRuntimeSession() {
            try {
                if (typeof _hasAnyRuntimeSession === 'function' && _hasAnyRuntimeSession()) return true;
            } catch { }

            const running = window.DoorpiRuntimeState?.running;
            return Array.isArray(running) && running.length > 0;
        }

        function shouldDeferAutoPrompt(status = latestStatus) {
            const force = !!status?.forceUpdate;
            if (isVisible) return false;
            if (!window._isIntroComplete) return true;
            if (!window._doorpiUserSessionReady) return true;
            if (document.body.classList.contains('user-picker-open')) return true;
            if (document.getElementById('doorpiUserPicker')?.style.display === 'flex') return true;
            if (window._isExternalAppRunning) return true;
            if (hasRuntimeSession()) return true;
            if (window.isDoorpiSessionTransitionActive?.()) return true;
            if (window.isGlobalLoading) return true;

            if (force) return false;

            if (document.querySelector('.profile-sync-overlay')) {
                window.DoorpiProfileSync?.deferConflictForUpdate?.();
            }
            if (window.isNavMenuOpen || ['opening', 'closing'].includes(window._navMenuPhase || 'closed')) return true;
            if (window.isModalOpen || window.isSetupOpen || window._vkbIsOpen) return true;
            if (typeof isCtxMenuOpen !== 'undefined' && isCtxMenuOpen) return true;
            if (typeof isEditModalOpen !== 'undefined' && isEditModalOpen) return true;
            if (window.isDoorpiOverlayOpen?.()) return true;
            if (isLaunchOverlayVisible()) return true;
            return false;
        }

        function scheduleEvaluate(delay = 1200) {
            if (retryTimer) clearTimeout(retryTimer);
            retryTimer = setTimeout(() => {
                retryTimer = 0;
                evaluate();
            }, delay);
        }

        function ensureBadge() {
            let badge = document.getElementById('doorpiUpdateBadge');
            if (badge) return badge;

            badge = document.createElement('button');
            badge.id = 'doorpiUpdateBadge';
            badge.className = 'doorpi-update-badge';
            badge.type = 'button';
            badge.tabIndex = 0;
            badge.innerHTML = `
                <span class="doorpi-update-badge-dot"></span>
                <span class="doorpi-update-badge-text">${t('updateBadgeText')}</span>
            `;
            badge.addEventListener('click', () => show(true));
            badge.addEventListener('keydown', (e) => {
                if (e.key !== 'Enter' && e.key !== ' ') return;
                e.preventDefault();
                show(true);
            });

            const profile = document.getElementById('btnTopProfile');
            if (profile && profile.parentNode) {
                profile.insertAdjacentElement('afterend', badge);
            } else {
                document.body.appendChild(badge);
            }
            return badge;
        }

        function updateBadge() {
            window.DoorpiNotifications?.setSystemUpdateStatus?.(latestStatus || {});
        }

        function ensurePrompt() {
            let prompt = document.getElementById('doorpiUpdatePrompt');
            if (prompt) return prompt;

            prompt = document.createElement('div');
            prompt.id = 'doorpiUpdatePrompt';
            prompt.className = 'doorpi-update-prompt';
            prompt.setAttribute('role', 'dialog');
            prompt.setAttribute('aria-modal', 'true');
            prompt.setAttribute('aria-labelledby', 'doorpiUpdatePromptTitle');
            prompt.innerHTML = `
                <div class="doorpi-update-shell">
                    <div class="doorpi-update-header">
                        <div>
                            <div class="doorpi-update-kicker">${t('updatePromptKicker')}</div>
                            <h2 id="doorpiUpdatePromptTitle">${t('updatePromptInitialTitle')}</h2>
                        </div>
                    </div>
                    <div class="doorpi-update-version-row" id="doorpiUpdateVersionRow"></div>
                    <p id="doorpiUpdatePromptSubtitle" class="doorpi-update-subtitle"></p>
                    <div class="doorpi-update-warning">${t('updatePromptWarning')}</div>
                    <div class="doorpi-update-actions">
                        <button id="doorpiUpdateStartBtn" class="doorpi-update-primary" type="button">${t('updatePromptStart')}</button>
                        <button id="doorpiUpdateLaterBtn" class="doorpi-update-secondary" type="button">${t('updatePromptLater')}</button>
                    </div>
                </div>
            `;
            document.body.appendChild(prompt);

            prompt.querySelector('#doorpiUpdateStartBtn')?.addEventListener('click', () => {
                hide(false, false);
                if (typeof postToHost === 'function') {
                    postToHost({ action: 'startSystemUpdate' });
                }
            });

            prompt.querySelector('#doorpiUpdateLaterBtn')?.addEventListener('click', () => {
                if (latestStatus?.forceUpdate) return;
                dismissCurrentTarget();
                hide(true);
            });

            prompt.addEventListener('keydown', (e) => {
                if (!isVisible) return;
                const buttons = Array.from(prompt.querySelectorAll('button'))
                    .filter(btn => !btn.hidden && !btn.disabled);
                const current = buttons.indexOf(document.activeElement);
                if (e.key === 'Escape' || e.key === 'Backspace') {
                    e.preventDefault();
                    if (latestStatus?.forceUpdate) return;
                    dismissCurrentTarget();
                    hide(true);
                    return;
                }
                if (['ArrowLeft', 'ArrowRight', 'ArrowUp', 'ArrowDown'].includes(e.key)) {
                    e.preventDefault();
                    const dir = (e.key === 'ArrowLeft' || e.key === 'ArrowUp') ? -1 : 1;
                    const next = buttons[(Math.max(0, current) + dir + buttons.length) % buttons.length];
                    next?.focus();
                }
            });

            return prompt;
        }

        function promptIsOpen() {
            const prompt = document.getElementById('doorpiUpdatePrompt');
            return !!(isVisible || prompt?.classList.contains('is-visible'));
        }

        function focusPromptPrimary() {
            const prompt = ensurePrompt();
            const active = document.activeElement;
            if (prompt.contains(active)) return;
            prompt.querySelector('#doorpiUpdateStartBtn')?.focus({ preventScroll: true });
        }

        function handlePromptKey(e) {
            if (!promptIsOpen()) return false;

            const prompt = ensurePrompt();
            const buttons = Array.from(prompt.querySelectorAll('button'))
                .filter(btn => !btn.hidden && !btn.disabled);
            const current = buttons.indexOf(document.activeElement);

            e.preventDefault();
            e.stopImmediatePropagation();

            if (e.key === 'Escape' || e.key === 'Backspace') {
                if (latestStatus?.forceUpdate) {
                    focusPromptPrimary();
                    return true;
                }
                dismissCurrentTarget();
                hide(true);
                return true;
            }

            if (['ArrowLeft', 'ArrowRight', 'ArrowUp', 'ArrowDown'].includes(e.key)) {
                const dir = (e.key === 'ArrowLeft' || e.key === 'ArrowUp') ? -1 : 1;
                const idx = current >= 0 ? current : 0;
                buttons[(idx + dir + buttons.length) % buttons.length]?.focus({ preventScroll: true });
                return true;
            }

            if (e.key === 'Enter' || e.key === ' ') {
                const activeButton = buttons.includes(document.activeElement)
                    ? document.activeElement
                    : prompt.querySelector('#doorpiUpdateStartBtn');
                activeButton?.click();
                return true;
            }

            focusPromptPrimary();
            return true;
        }

        function handlePromptPointer(e) {
            if (!promptIsOpen()) return false;

            const prompt = ensurePrompt();
            const button = e.target?.closest?.('#doorpiUpdatePrompt button');
            if (button && prompt.contains(button)) return false;

            e.preventDefault();
            e.stopImmediatePropagation();
            focusPromptPrimary();
            return true;
        }

        function renderPrompt() {
            const prompt = ensurePrompt();
            const title = prompt.querySelector('#doorpiUpdatePromptTitle');
            const sub = prompt.querySelector('#doorpiUpdatePromptSubtitle');
            const versions = prompt.querySelector('#doorpiUpdateVersionRow');
            const kicker = prompt.querySelector('.doorpi-update-kicker');
            const startBtn = prompt.querySelector('#doorpiUpdateStartBtn');
            const laterBtn = prompt.querySelector('#doorpiUpdateLaterBtn');

            const status = latestStatus || {};
            const force = !!status.forceUpdate;
            const parts = [];
            if (status.doorpiUpdateAvailable) parts.push('Doorpi');
            if (status.updaterUpdateAvailable) parts.push(t('updatePromptSystemComponents'));
            const scope = parts.length ? parts.join(' + ') : 'Doorpi';

            prompt.classList.toggle('is-force', force);
            if (kicker) kicker.textContent = force ? t('updatePromptForceKicker') : t('updatePromptKicker');
            if (title) title.textContent = force ? t('updatePromptForceTitle') : t('updatePromptInitialTitle');
            if (sub) {
                sub.textContent = force ? t('updatePromptForceSubtitle') : t('updatePromptSubtitle');
            }
            if (startBtn) startBtn.textContent = force ? t('updatePromptForceContinue') : t('updatePromptStart');
            if (laterBtn) {
                laterBtn.hidden = force;
                laterBtn.disabled = force;
            }

            if (versions) {
                const doorpi = status.doorpiUpdateAvailable
                    ? `<span>Doorpi ${esc(status.localDoorpiVersion || '--')} -> ${esc(status.remoteDoorpiVersion || '--')}</span>`
                    : '';
                const updater = status.updaterUpdateAvailable
                    ? `<span>Updater ${esc(status.localUpdaterVersion || '--')} -> ${esc(status.remoteUpdaterVersion || '--')}</span>`
                    : '';
                versions.innerHTML = [doorpi, updater].filter(Boolean).join('');
            }
        }

        function show(manual = false) {
            if (!hasUpdate(latestStatus)) return;

            if (!manual) {
                if (!latestStatus?.forceUpdate && targetKey(latestStatus) === dismissedTarget()) return;
                if (shouldDeferAutoPrompt()) {
                    scheduleEvaluate(1500);
                    return;
                }
            }

            window.DoorpiProfileSync?.deferConflictForUpdate?.();
            renderPrompt();
            const prompt = ensurePrompt();
            isVisible = true;
            prompt.classList.add('is-visible');
            document.body.classList.add('doorpi-update-modal-open');
            window.updateDoorpiQuickMenuAvailability?.();
            window.DoorpiUiSound?.play('confirm');
            requestAnimationFrame(() => {
                focusPromptPrimary();
                window.updateNavHint?.();
            });
        }

        function hide(refocus = false, resumeProfileConflict = true) {
            const prompt = document.getElementById('doorpiUpdatePrompt');
            isVisible = false;
            prompt?.classList.remove('is-visible');
            document.body.classList.remove('doorpi-update-modal-open');
            window.updateDoorpiQuickMenuAvailability?.();
            if (refocus) setTimeout(() => recoverGlobalFocus?.(), 60);
            if (resumeProfileConflict) window.DoorpiProfileSync?.resumePendingConflict?.();
        }

        function evaluate() {
            if (!hasUpdate(latestStatus)) {
                hide(false);
                return;
            }
            updateBadge();
            show(false);
        }

        function setStatus(status) {
            latestStatus = { ...(latestStatus || {}), ...(status || {}) };
            clearDismissalIfResolved(latestStatus);
            updateBadge();
            evaluate();
        }

        function injectStyles() {
            if (document.getElementById('doorpi-update-prompt-styles')) return;
            const style = document.createElement('style');
            style.id = 'doorpi-update-prompt-styles';
            style.textContent = `
                .doorpi-update-badge {
                    position: fixed;
                    top: clamp(82px, 9.6vh, 112px);
                    left: clamp(96px, 8.2vw, 150px);
                    z-index: 8001;
                    display: inline-flex;
                    align-items: center;
                    gap: 9px;
                    height: 34px;
                    padding: 0 14px;
                    border: 1px solid rgba(255,255,255,0.18);
                    border-radius: 999px;
                    background: rgba(12, 22, 38, 0.72);
                    color: rgba(255,255,255,0.88);
                    font-size: 12px;
                    font-weight: 700;
                    letter-spacing: 0.04em;
                    text-transform: uppercase;
                    box-shadow: 0 14px 35px rgba(0,0,0,0.28);
                    backdrop-filter: blur(16px);
                    cursor: pointer;
                    opacity: 0;
                    transform: translateY(-8px);
                    pointer-events: none;
                    transition: opacity .25s ease, transform .25s ease, border-color .2s ease;
                }
                .doorpi-update-badge.is-visible {
                    opacity: 1;
                    transform: translateY(0);
                    pointer-events: auto;
                }
                body.nav-menu-active .doorpi-update-badge,
                body.nav-menu-closing .doorpi-update-badge {
                    opacity: 0 !important;
                    transform: translateY(-8px) !important;
                    pointer-events: none !important;
                }
                .doorpi-update-badge:focus,
                .doorpi-update-badge:hover {
                    border-color: rgba(255,255,255,0.65);
                    outline: none;
                }
                .doorpi-update-badge-dot {
                    width: 8px;
                    height: 8px;
                    border-radius: 50%;
                    background: #58d9ff;
                    box-shadow: 0 0 16px rgba(88,217,255,0.95);
                }
                .doorpi-update-badge.is-force .doorpi-update-badge-dot {
                    background: #ff6d6d;
                    box-shadow: 0 0 16px rgba(255,109,109,0.95);
                }
                .doorpi-update-prompt {
                    position: fixed;
                    inset: 0;
                    z-index: 30000;
                    display: flex;
                    align-items: center;
                    justify-content: center;
                    padding: 42px;
                    background:
                        radial-gradient(ellipse at 50% 42%, rgba(0,0,0,0.18), transparent 46%),
                        rgba(1, 5, 15, 0.68);
                    opacity: 0;
                    pointer-events: none;
                    transition: opacity .22s ease;
                }
                .doorpi-update-prompt.is-visible {
                    opacity: 1;
                    pointer-events: auto;
                }
                .doorpi-update-shell {
                    position: relative;
                    width: min(760px, 92vw);
                    overflow: hidden;
                    padding: 30px 36px 28px;
                    border: 1px solid rgba(255,255,255,0.14);
                    border-radius: 8px;
                    background:
                        linear-gradient(90deg, rgba(255,255,255,0.16), rgba(255,255,255,0.04) 42%, transparent 78%) 0 0 / 100% 2px no-repeat,
                        linear-gradient(180deg, rgba(24,27,36,0.94), rgba(11,13,20,0.94));
                    box-shadow: 0 34px 86px rgba(0,0,0,0.66), inset 0 1px 0 rgba(255,255,255,0.08);
                    color: rgba(255,255,255,0.94);
                    transform: translateY(14px) scale(.99);
                    transition: transform .22s ease;
                }
                .doorpi-update-shell::before {
                    content: '';
                    position: absolute;
                    inset: 0;
                    background:
                        linear-gradient(90deg, rgba(255,255,255,0.035), transparent 22%, transparent 82%, rgba(255,255,255,0.025)),
                        radial-gradient(ellipse at 86% -18%, rgba(255,255,255,0.055), transparent 36%);
                    pointer-events: none;
                }
                .doorpi-update-shell::after {
                    content: '';
                    position: absolute;
                    left: 0;
                    top: 32px;
                    bottom: 32px;
                    width: 3px;
                    border-radius: 0 4px 4px 0;
                    background: linear-gradient(180deg, transparent, rgba(255,255,255,0.18), transparent);
                    pointer-events: none;
                }
                .doorpi-update-prompt.is-visible .doorpi-update-shell {
                    transform: translateY(0) scale(1);
                }
                .doorpi-update-prompt.is-force .doorpi-update-shell {
                    border-color: rgba(255,255,255,0.18);
                    background:
                        linear-gradient(90deg, rgba(255,110,110,0.42), rgba(255,255,255,0.04) 44%, transparent 78%) 0 0 / 100% 2px no-repeat,
                        linear-gradient(180deg, rgba(25,27,36,0.95), rgba(11,13,20,0.95));
                }
                .doorpi-update-header {
                    position: relative;
                    display: flex;
                    align-items: flex-start;
                    justify-content: space-between;
                    gap: 22px;
                }
                .doorpi-update-kicker {
                    position: relative;
                    display: block;
                    margin: 0 0 12px;
                    color: rgba(255,255,255,0.50);
                    font-size: 12px;
                    font-weight: 800;
                    letter-spacing: 0.14em;
                    text-transform: uppercase;
                }
                .doorpi-update-shell h2 {
                    position: relative;
                    margin: 0;
                    font-size: clamp(30px, 2.8vw, 42px);
                    line-height: 1.08;
                    font-weight: 760;
                    letter-spacing: 0;
                }
                .doorpi-update-subtitle {
                    position: relative;
                    margin: 18px 0 0;
                    max-width: 620px;
                    color: rgba(255,255,255,0.62);
                    font-size: 15px;
                    line-height: 1.42;
                }
                .doorpi-update-version-row {
                    position: relative;
                    display: flex;
                    flex-wrap: wrap;
                    gap: 10px;
                    margin: 18px 0 0;
                }
                .doorpi-update-version-row span {
                    padding: 7px 10px;
                    border-radius: 6px;
                    border: 1px solid rgba(255,255,255,0.13);
                    background: rgba(255,255,255,0.07);
                    color: rgba(255,255,255,0.74);
                    font-size: 12px;
                    font-weight: 700;
                }
                .doorpi-update-warning {
                    position: relative;
                    margin: 20px 0 0;
                    padding-top: 13px;
                    border-top: 1px solid rgba(255,255,255,0.09);
                    color: rgba(255,255,255,0.52);
                    font-size: 12px;
                }
                .doorpi-update-actions {
                    position: relative;
                    display: flex;
                    justify-content: flex-end;
                    gap: 14px;
                    margin-top: 24px;
                }
                .doorpi-update-actions button {
                    min-width: 190px;
                    height: 42px;
                    border-radius: 8px;
                    border: 1px solid rgba(255,255,255,0.16);
                    color: #fff;
                    font-size: 15px;
                    font-weight: 800;
                    cursor: pointer;
                    outline: none;
                    transition: transform .16s ease, border-color .16s ease, background .16s ease, box-shadow .16s ease;
                }
                .doorpi-update-primary {
                    background: rgba(255,255,255,0.90);
                    color: #080c16;
                    box-shadow: 0 12px 28px rgba(0,0,0,0.28);
                }
                .doorpi-update-secondary {
                    background: rgba(255,255,255,0.075);
                }
                .doorpi-update-actions button:focus,
                .doorpi-update-actions button.nav-focused-el,
                .doorpi-update-actions button:hover {
                    transform: translateY(-1px) scale(1.015);
                    border-color: rgba(70,155,255,0.96);
                    box-shadow:
                        0 0 0 3px rgba(70,155,255,0.32),
                        0 0 0 7px rgba(70,155,255,0.10),
                        0 16px 32px rgba(0,0,0,0.32);
                }
                .doorpi-update-actions .doorpi-update-primary,
                .doorpi-update-actions .doorpi-update-primary:focus,
                .doorpi-update-actions .doorpi-update-primary:hover,
                .doorpi-update-actions .doorpi-update-primary.nav-focused-el {
                    background: #fff;
                    color: #080c16;
                    border-color: rgba(70,155,255,0.96);
                }
                .doorpi-update-actions .doorpi-update-secondary:focus,
                .doorpi-update-actions .doorpi-update-secondary:hover,
                .doorpi-update-actions .doorpi-update-secondary.nav-focused-el {
                    background: rgba(70,155,255,0.12);
                    color: #fff;
                }
                @media (max-width: 720px) {
                    .doorpi-update-prompt { padding: 18px; }
                    .doorpi-update-shell { padding: 28px; }
                    .doorpi-update-actions { flex-direction: column; }
                    .doorpi-update-actions button { width: 100%; }
                    .doorpi-update-badge {
                        top: clamp(76px, 9vh, 98px);
                        left: clamp(24px, 4vw, 60px);
                    }
                }
            `;
            document.head.appendChild(style);
        }

        injectStyles();
        ensureBadge();

        window.isDoorpiUpdatePromptOpen = promptIsOpen;
        document.addEventListener('keydown', handlePromptKey, true);
        document.addEventListener('keyup', (e) => {
            if (!promptIsOpen()) return;
            e.preventDefault();
            e.stopImmediatePropagation();
        }, true);
        ['pointerdown', 'pointerup', 'mousedown', 'mouseup', 'click', 'dblclick', 'touchstart', 'touchend'].forEach(type => {
            document.addEventListener(type, handlePromptPointer, true);
        });

        window.DoorpiUpdatePrompt = {
            setStatus,
            evaluate,
            show: () => show(true),
            hide: () => hide(true),
            hasPendingUpdate: () => hasUpdate(latestStatus) && (
                !!latestStatus?.forceUpdate || targetKey(latestStatus) !== dismissedTarget()
            ),
            refreshBadge: updateBadge
        };

        window.addEventListener('message', (event) => {
            const data = event.data;
            const type = typeof data === 'string' ? data : data?.type;
            if (type === 'doorpi:intro:complete') scheduleEvaluate(120);
            if (type === 'currentUserUpdated') scheduleEvaluate(420);
            if (type === 'userSwitchComplete') scheduleEvaluate(520);
        });

        window.addEventListener('focus', () => scheduleEvaluate(220));
        document.addEventListener('visibilitychange', () => {
            if (!document.hidden) scheduleEvaluate(220);
        });
    })();
    

    const refreshClocks = () => {
        const time = new Date().toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' });
        document.querySelectorAll('#clock, .doorpi-user-clock').forEach(clock => { clock.innerText = time; });
    };
    refreshClocks();
    setInterval(refreshClocks, 1000);

    function _scheduleGameLaunchFocusRestore() {
        window.resetDoorpiGamepadInputState?.();
        const state = window._doorpiGameLaunchFocusState || { descriptor: null, restored: false };
        window._doorpiGameLaunchFocusState = state;
        if (state.restored) {
            window._doorpiPendingGameReturnFocus = false;
            return;
        }
        const overlay = document.getElementById('gameLaunchOverlay');
        if (overlay?.classList.contains('visible') &&
            overlay.classList.contains('execution-lock-visible')) {
            window._doorpiPendingGameReturnFocus = true;
            return;
        }

        window._doorpiPendingGameReturnFocus = false;
        const token = Number(window._doorpiReturnFocusToken || 0) + 1;
        window._doorpiReturnFocusToken = token;
        const restore = (attempt = 0) => {
            requestAnimationFrame(() => {
                if (window._doorpiReturnFocusToken !== token || state.restored) return;
                const currentOverlay = document.getElementById('gameLaunchOverlay');
                if (currentOverlay?.classList.contains('visible') &&
                    currentOverlay.classList.contains('execution-lock-visible')) {
                    window._doorpiPendingGameReturnFocus = true;
                    return;
                }
                const focused = window.isNavMenuOpen
                    ? window._navMenuFocusGameReturnTarget?.(state.descriptor) === true
                    : window.DoorpiNavigation?.focusRegion('home', 0) === true;
                if (focused) {
                    state.restored = true;
                    return;
                }
                if (attempt < 20) setTimeout(() => restore(attempt + 1), 50);
            });
        };
        restore();
    }

    function _restorePendingGameReturnFocus() {
        if (window._doorpiPendingGameReturnFocus !== true) return;
        const overlay = document.getElementById('gameLaunchOverlay');
        if (overlay?.classList.contains('visible') &&
            overlay.classList.contains('execution-lock-visible')) return;
        if (window._doorpiGameReturnFocusTimer) return;
        window._doorpiGameReturnFocusTimer = setTimeout(() => {
            window._doorpiGameReturnFocusTimer = 0;
            if (window._doorpiPendingGameReturnFocus === true)
                _scheduleGameLaunchFocusRestore();
        }, 200);
    }

    /* Seção: Ponte com o host */
    // ── GERADOR DE FALLBACKS SVG ──────────────────────────────────────────
    window.generateFallbackSvg = function (name, type, iconBase64 = '', forceLetter = false) {
        const makeSvg = (svg) => "data:image/svg+xml;base64," + btoa(unescape(encodeURIComponent(svg)));
        const safeIcon = String(iconBase64 || '').replace(/"/g, '&quot;').trim();
        const hasIcon = !!safeIcon;
        const escapeSvgText = value => String(value || 'App').replace(/[&<>"']/g, char => ({
            '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&apos;'
        }[char]));
        const fitFallbackName = (value, maxWidth, fontSize) => {
            const raw = String(value || 'App').trim() || 'App';
            const canvas = document.createElement('canvas');
            const context = canvas.getContext('2d');
            if (!context) return raw;
            context.font = `600 ${fontSize}px Arial, sans-serif`;
            if (context.measureText(raw).width <= maxWidth) return raw;
            let low = 0;
            let high = raw.length;
            while (low < high) {
                const middle = Math.ceil((low + high) / 2);
                if (context.measureText(`${raw.slice(0, middle).trimEnd()}…`).width <= maxWidth) low = middle;
                else high = middle - 1;
            }
            return `${raw.slice(0, Math.max(1, low)).trimEnd()}…`;
        };
        const fitFallbackTypography = (value, maxWidth, maxFontSize, minFontSize) => {
            const raw = String(value || 'App').trim() || 'App';
            const canvas = document.createElement('canvas');
            const context = canvas.getContext('2d');
            if (!context) return { text: raw, fontSize: minFontSize };

            let fontSize = maxFontSize;
            while (fontSize > minFontSize) {
                context.font = `650 ${fontSize}px Arial, sans-serif`;
                if (context.measureText(raw).width <= maxWidth) break;
                fontSize -= 2;
            }
            return {
                text: fitFallbackName(raw, maxWidth, fontSize),
                fontSize
            };
        };
        const iconSvg = (w, h, mainSize, blurSize, fontSize, textY, horizontalPadding) => {
            const xMain = (w - mainSize) / 2;
            const yMain = (h - mainSize) / 2;
            const xBlur = (w - blurSize) / 2;
            const yBlur = (h - blurSize) / 2;
            const fittedName = escapeSvgText(fitFallbackName(name, w - (horizontalPadding * 2), fontSize));
            return `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 ${w} ${h}">
                <defs>
                    <filter id="doorpiIconBlur"><feGaussianBlur stdDeviation="${Math.round(Math.min(w, h) * 0.08)}"/></filter>
                    <radialGradient id="doorpiShade" cx="50%" cy="45%" r="75%">
                        <stop offset="0%" stop-color="#30365f"/>
                        <stop offset="100%" stop-color="#070812"/>
                    </radialGradient>
                </defs>
                <rect width="${w}" height="${h}" fill="url(#doorpiShade)"/>
                <image href="data:image/png;base64,${safeIcon}" x="${xBlur}" y="${yBlur}" width="${blurSize}" height="${blurSize}" preserveAspectRatio="xMidYMid meet" opacity="0.7" filter="url(#doorpiIconBlur)"/>
                <rect width="${w}" height="${h}" fill="#03040c" opacity="0.35"/>
                <image href="data:image/png;base64,${safeIcon}" x="${xMain}" y="${yMain}" width="${mainSize}" height="${mainSize}" preserveAspectRatio="xMidYMid meet"/>
                <text x="${w / 2}" y="${textY}" text-anchor="middle" fill="#eef4ff" font-family="Arial, sans-serif" font-size="${fontSize}" font-weight="600">${fittedName}</text>
            </svg>`;
        };
        const genericSvg = (w, h, maxFontSize, minFontSize, horizontalPadding) => {
            const fitted = fitFallbackTypography(name, w - (horizontalPadding * 2), maxFontSize, minFontSize);
            const fittedName = escapeSvgText(fitted.text);
            return `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 ${w} ${h}">
                <defs>
                    <linearGradient id="doorpiGenericShade" x1="0" y1="0" x2="1" y2="1">
                        <stop offset="0%" stop-color="#202638"/>
                        <stop offset="52%" stop-color="#121827"/>
                        <stop offset="100%" stop-color="#090d17"/>
                    </linearGradient>
                </defs>
                <rect width="${w}" height="${h}" fill="url(#doorpiGenericShade)"/>
                <path d="M${horizontalPadding} ${h * 0.5 + fitted.fontSize * 0.92}H${w - horizontalPadding}" stroke="#eef4ff" stroke-opacity="0.14" stroke-width="2"/>
                <text x="${w / 2}" y="${h * 0.5}" dominant-baseline="middle" text-anchor="middle" fill="#eef4ff" font-family="Arial, sans-serif" font-size="${fitted.fontSize}" font-weight="650" letter-spacing="0.2">${fittedName}</text>
            </svg>`;
        };

        if (type === 'grid') {
            if (hasIcon) return makeSvg(iconSvg(600, 900, 190, 760, 34, 820, 42));
            return makeSvg(genericSvg(600, 900, 54, 32, 54));

        } else if (type === 'horizontal') {
            if (hasIcon) return makeSvg(iconSvg(920, 430, 150, 560, 28, 376, 46));
            return makeSvg(genericSvg(920, 430, 58, 34, 72));

        } else if (type === 'logo') {
            if (hasIcon) return makeSvg(`<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 800 150"><image href="data:image/png;base64,${safeIcon}" x="0" y="18" width="112" height="112" preserveAspectRatio="xMidYMid meet"/></svg>`);
            // LOGO: Alinhado à esquerda (x="0") e mais para baixo (y="80%") para casar com a posição real
            return makeSvg(`<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 800 150"><rect width="800" height="150" fill="transparent"/></svg>`);

        } else if (type === 'banner') {
            // BANNER: 100% TRANSPARENTE (Deixa o Blob brilhar!)
            return makeSvg(`<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 1920 1080"><rect width="1920" height="1080" fill="transparent"/></svg>`);
        }

        return '';
    };

    /* Seção: Ponte com o host */
    window.chrome.webview.addEventListener('message', event => {
        try {
            const data = JSON.parse(event.data);

            // Session data is fetched again for the chosen user at login. Do not
            // build cards, fallback canvases or images behind profile selection.
            if (window._doorpiUserSessionReady !== true &&
                ['renderGames', 'newGame', 'nativeAppsLoaded', 'storesAppsLoaded',
                    'showLoadingCards', 'bootstrapStarted'].includes(data.type)) return;
            console.log("Mensagem recebida no JS:", data);

            // ── INJEÇÃO DE FALLBACKS (SEM ARTE) ──────────────────────────────────
            const applyFallbacks = (item) => {
                const name = item.name || item.Name || "App";
                const iconBase64 = item.iconBase64 || item.IconBase64 || '';

                // 1. Grid Vertical (Inicial)
                const gridKey = item.imageData !== undefined ? 'imageData' : (item.GridImage !== undefined ? 'GridImage' : null);
                if (gridKey && !item[gridKey]) item[gridKey] = window.generateFallbackSvg(name, 'grid', iconBase64);

                // 2. Grid Horizontal (Inicial)
                const horizKey = item.horizontalImage !== undefined ? 'horizontalImage' : (item.GridHorizontalImage !== undefined ? 'GridHorizontalImage' : null);
                if (horizKey && !item[horizKey]) item[horizKey] = window.generateFallbackSvg(name, 'horizontal', iconBase64);

                // 3. Logo (Nome)
                const logoKey = item.logo !== undefined ? 'logo' : (item.LogoImage !== undefined ? 'LogoImage' : null);
                if (logoKey && !item[logoKey]) item[logoKey] = window.generateFallbackSvg(name, 'logo', iconBase64);

                // 4. Banner (Transparente para o Blob)
                const bannerKey = item.hero !== undefined ? 'hero' : (item.HeroImage !== undefined ? 'HeroImage' : null);
                if (bannerKey && !item[bannerKey]) item[bannerKey] = window.generateFallbackSvg(name, 'banner');
            };

            // Substitui o bloco renderGames existente
            if (data.type === 'renderGames' && data.games) {
                window.DoorpiFirstRunTutorial?.maybeShow?.();
                data.games.forEach(applyFallbacks);

                const wasOnMedia = typeof window.getCurrentHomeTab === 'function'
                    && window.getCurrentHomeTab() === 'media';

                // Snapshot do hero atual antes do setBatch trocar tudo
                const heroSnapSrc = document.getElementById('bgBlur')?.src || '';
                const heroSnapLogo = document.getElementById('gameLogo')?.src || '';
                const heroSnapHoriz = document.getElementById('heroImage')?.src || '';

                const sessionNewCount = _countSessionNewGames(data.games || []);
                data._doorpiRenderHandled = true;
                _scheduleRenderGamesBatch({
                    games: data.games || [],
                    silent: sessionNewCount > DOORPI_BULK_LIBRARY_THRESHOLD || _libraryUpdateShouldWait(),
                    wasOnMedia,
                    heroSnapSrc,
                    heroSnapLogo,
                    heroSnapHoriz
                });

                // Se estava na mídia, devolve o hero que estava ativo
            }
            else if (data.type === 'newGame') applyFallbacks(data);
            else if (data.type === 'nativeAppsLoaded' && data.apps) data.apps.forEach(applyFallbacks);
            // ─────────────────────────────────────────────────────────────────────
            // ─────────────────────────────────────────────────────────────────────

            // 1. Quando o C# envia um ÚNICO jogo novo
            if (data.type === 'editLaunchCommandSelected') {
                window._editLaunchCommandBrowseResult?.(data.path || '');
            }
            else if (data.type === 'gameTrailerSelected') {
                window._editTrailerBrowseResult?.(data.path || '');
            }
            else if (data.type === 'gameUpdated') {
                const gameId = data.gameId || '';
                const patch = data.game || {};
                if (gameId && window.AppStore) {
                    applyFallbacks(patch);
                    window.AppStore.mutations.patchItem('games', gameId, patch);
                }
            }
            else if (data.type === 'mediaUpdated') {
                const appId = data.appId || '';
                const patch = data.app || {};
                if (appId && window.AppStore) {
                    applyFallbacks(patch);
                    window.AppStore.mutations.patchItem('media', appId, patch);
                }
            }
            else if (data.type === 'gameTrailerUpdated') {
                const gameId = data.gameId || '';
                const source = data.source || '';
                const trailerType = data.trailerType || '';
                window.AppStore?.mutations?.patchItem?.('games', gameId, { trailerSource: source, trailerType });
            }
            else if (data.type === 'gameTrailerUpdateFailed') {
                console.error('[Trailer] Não foi possível salvar o trailer selecionado.');
            }
            else if (data.type === 'newGame') {
                const channel = (data.isMedia || data.tab === 'media' || data.appUrl !== undefined || data.appType !== undefined) ? 'media' : 'games';
                _enqueueNewGameForLibrary(channel, data);
            }
            // 2. Quando o C# envia A LISTA COMPLETA de uma vez (Início do App)
            else if (data.type === 'renderGames' && !data._doorpiRenderHandled) {
                _scheduleRenderGamesBatch({
                    games: data.games || [],
                    silent: _countSessionNewGames(data.games || []) > DOORPI_BULK_LIBRARY_THRESHOLD || _libraryUpdateShouldWait()
                });
            }
            else if (data.type === 'gamesRemoved' && Array.isArray(data.games)) {
                data.games.forEach(game => {
                    const id = game.id || game.launchUrl || game.LaunchUrl || game.path || game.Path;
                    if (!id) return;
                    window.newGameIdsThisSession?.delete(id);
                    window.AppStore?.mutations?.removeItem('games', id);
                    window._navMenuRemoveItem?.('games', id);
                });
            }
            // app.js — handler de mensagens do C#
            else if (data.type === 'windowFocused') {
                if (window._doorpiClosingGame === true) {
                    window._isDoorpiFocused = true;
                    window.isDoorpiFocused = true;
                    window._isExternalAppRunning = true;
                    window._stopSystemAudio();
                    return;
                }
                window.isGameLaunchActive = false;
                window._doorpiGameInputSuppressedUntil = 0;
                window.isMediaAppActive = false;
                window.isStoreSessionActive = false;
                const launchOverlay = document.getElementById('gameLaunchOverlay');
                const isExecutionLockVisible = !!(launchOverlay &&
                    launchOverlay.classList.contains('visible') &&
                    launchOverlay.classList.contains('execution-lock-visible'));
                const isTransientLaunchOverlayVisible = !!(launchOverlay &&
                    launchOverlay.classList.contains('visible') &&
                    !isExecutionLockVisible);
                const isWaitingForValidGameWindowVisible = _isWaitingForValidGameWindowOverlayVisible();
                const isAnyLaunchLoadingVisible = _isAnyLaunchLoadingOverlayVisible();

                const shouldMuteDoorpiAudio = _readDoorpiAudioMuteFlag(data);

                if (data.appAlive !== undefined ||
                    data.hasBlockingSession !== undefined ||
                    data.hasLiveExternalSession !== undefined ||
                    data.shouldMuteDoorpiAudio !== undefined) {
                    window._isExternalAppRunning = shouldMuteDoorpiAudio;
                }

                if (isExecutionLockVisible) {
                    window._isExternalAppRunning = true;
                    window.isMediaAppActive = true;
                    _ensureExecutionOverlayRefreshLoop();
                    _refreshExecutionOverlayFromRuntime();
                }
                if (isWaitingForValidGameWindowVisible) {
                    window._isExternalAppRunning = true;
                }

                window._isDoorpiFocused = true;
                window.isDoorpiFocused = true;

                if (!window._vkbIsOpen && data.focusCarousel === true) {
                    window._doorpiPendingGameReturnFocus = true;
                    _restorePendingGameReturnFocus();
                } else if (!window._vkbIsOpen && data.focusCarousel !== false) {
                    scheduleDoorpiFocusRecovery();
                }

                if (window._isExternalAppRunning) {
                    window._stopSystemAudio();

                } else {
                    // Gap de transição: se houver sessão ativa, sobe direto para EM EXECUÇÃO
                    // em vez de esconder o overlay no retorno de foco.

                    window._startSystemAudio(true);
                }
            }
            else if (data.type === 'appProcessDied') {
                if (Array.isArray(data.running)) {
                    window.DoorpiRuntimeState.running = data.running;
                    _syncWebAppConflictEntryFromRuntime();
                    refreshRuntimeCards();
                }
                const shouldMuteDoorpiAudio = _readDoorpiAudioMuteFlag(
                    data,
                    window.DoorpiRuntimeState.running.length > 0
                );
                window._syncSystemAudioFromRuntime(shouldMuteDoorpiAudio);
            }
            else if (data.type === 'scanProgress') {
                const folderName = data.folderName || '';
                window.setInlineScanStatus?.(true, t('inlineScanReadingFolder', folderName));
            }
            else if (data.type === 'runtimeSessionsChanged') {
                const incomingSessions = Array.isArray(data.running) ? data.running : [];
                const suppressStaleClosedGame = window._doorpiClosingGame === true ||
                    Date.now() < (window._doorpiSuppressClosedGameRuntimeUntil || 0);
                window.DoorpiRuntimeState.running = suppressStaleClosedGame
                    ? incomingSessions.filter(entry => entry?.channel !== 'games' && entry?.kind !== 'game')
                    : incomingSessions;
                _syncWebAppConflictEntryFromRuntime();
                refreshRuntimeCards();
                if (window._doorpiClosingGame === true) {
                    window._syncSystemAudioFromRuntime(true);
                    _clearExecutionOverlayCloseTimer();
                    _stopExecutionOverlayRefreshLoop();
                    return;
                }
                const shouldMuteDoorpiAudio = _readDoorpiAudioMuteFlag(
                    data,
                    window.DoorpiRuntimeState.running.length > 0
                );
                window._syncSystemAudioFromRuntime(shouldMuteDoorpiAudio);
                if (_hasAnyRuntimeSession()) {
                    _clearExecutionOverlayCloseTimer();
                    _ensureExecutionOverlayRefreshLoop();
                    _refreshExecutionOverlayFromRuntime();
                } else if (_isExecutionOverlayVisible()) {
                    if (_isGpuUpdaterExecutionLockOwned()) {
                        _clearExecutionOverlayCloseTimer();
                        return;
                    }
                    _clearExecutionOverlayCloseTimer();
                    window._executionOverlayCloseTimer = setTimeout(() => {
                        window._executionOverlayCloseTimer = 0;
                        if (_hasAnyRuntimeSession()) return;
                        if (!_isExecutionOverlayVisible()) return;
                        window.isMediaAppActive = false;
                        window._lastExecutionLockData = null;
                        window._executionOverlayVisualKey = '';
                        GameLaunchOverlay.hide();
                        _stopExecutionOverlayRefreshLoop();
                        requestAnimationFrame(_restorePendingGameReturnFocus);
                    }, 450);
                } else {
                    _stopExecutionOverlayRefreshLoop();
                }
            }
            else if (data.type === 'windowLostFocus') {
                window._isDoorpiFocused = false;
                window._stopSystemAudio();
            }
            else if (data.type === 'openUserPicker') {
                const picker = document.getElementById('doorpiUserPicker');
                const isPickerOpen = picker && picker.style.display !== 'none';


                if (window.isSetupOpen) return;

                if (!window.isNavMenuOpen && !window.isModalOpen && !window._vkbIsOpen && !isPickerOpen) {
                    postToHost({ action: 'requestUsers' });
                }
            }
            else if (data.type === 'openQuickPanel') {
                if (window.isDoorpiUpdatePromptOpen?.()) return;
                if (window.isDoorpiFileBrowserOpen?.()) return;
                window.DoorpiQuickPanel?.toggle?.();
            }
            else if (data.type === 'displaySettings') {
                window.DoorpiDisplayMetrics.dpiScale = Math.max(0.5, Number(data.systemDpiScale) || 1);
                window.DoorpiLayoutScale?.apply?.(data.layoutScale, true);
                window._setupRefreshLayoutReference?.();
            }
            else if (data.type === 'extensionsList' || data.type === 'extensionUpdatesList') {
                if (data.type === 'extensionUpdatesList') {
                    window._pendingExtensionUpdates = data.updates || {};
                }
                if (data.updates) {
                    window._pendingExtensionUpdates = data.updates || {};
                }
                window.DoorpiNotifications?.setExtensionUpdates?.(window._pendingExtensionUpdates);
                // Atualiza a lista na nova interface do Nav Menu se estiver aberta
                if (document.getElementById('navExtensionsList')) {
                    window._renderNavExtensionsList?.(data.extensions || [], data.status || '', data.message || '', window._pendingExtensionUpdates);
                }
            }
            else if (data.type === 'installedAppsList') {
                // A consulta leve terminou. Encerrar apenas o indicador do próprio
                // modal — hideLoading também executa lógica de foco da Home.
                window.setInlineScanStatus?.(false);
                if (_replaceInstalledAppsIfChanged(data.apps)) {
                    _patchInstalledAppsModalInPlace();
                }
            }
            else if (data.type === 'installedAppsUpdated') {
                const modal = document.getElementById('addGameContainer');
                if (!modal || modal.style.display === 'none') return;
                if (_replaceInstalledAppsIfChanged(data.apps)) {
                    _patchInstalledAppsModalInPlace();
                }
            }
            else if (data.type === 'installedAppsRequestCompleted') {
                // Fallback para falhas no detector: encerra o estado visual sem tocar
                // no modal nem no foco atual.
                window.setInlineScanStatus?.(false);
            }
            else if (data.type === 'nativeAppsLoaded') {
                if (data.apps) {
                    window._mediaGamepadConfig = window._mediaGamepadConfig || {};
                    data.apps.forEach(app => {
                        window._mediaGamepadConfig[app.Id] = !!app.DisableGamepadControl;
                    });

                    // Aplica aos cards que já possam estar ativos no DOM
                    document.querySelectorAll('.card[data-app-id]').forEach(card => {
                        const id = card.dataset.appId;
                        if (window._mediaGamepadConfig[id] !== undefined) {
                            card.dataset.disableGamepadControl = window._mediaGamepadConfig[id] ? 'true' : 'false';
                        }
                    });
                }
            }
            else if (data.type === 'gameAdditionProgress') {
                let label = document.querySelector('#gameGrid .library-loading-copy');
                if (!label) {
                    window.showLoadingCards?.(1, 'games', true);
                    label = document.querySelector('#gameGrid .library-loading-copy');
                }
                if (label) label.textContent = t(data.stage, data.name);
            }
            else if (data.type === 'clearLoadingCards') {
                clearLoadingCards(data.tab || 'games');
                if (!data.tab) clearLoadingCards('media');
            }
            else if (data.type === 'showLoadingCards') {
                window.showLoadingCards?.(data.count || 1, data.tab || 'games');
            }
            else if (data.type === 'showSetup') {
                const open = () => {
                    if (typeof openSetup === 'function') openSetup();
                };
                if (window.DoorpiIntro?.isRunning?.()) {
                    window.DoorpiIntro.prepareSetupHandoff?.(open);
                }
                else open();
            }
            else if (data.type === 'profilePhotoSelected') {
                window._setupHandlePhotoSelected?.(data.base64);
            }
            else if (data.type === 'profilePhotoArtworkResults' ||
                     data.type === 'profilePhotoGameSuggestions' ||
                     data.type === 'profilePhotoSourceProgress' ||
                     data.type === 'profilePhotoSourceLoaded' ||
                     data.type === 'profilePhotoSourceFailed' ||
                     data.type === 'profilePhotoSourceCanceled') {
                window._profilePhotoPickerHandleMessage?.(data);
            }
            else if (data.type === 'steamGridArtworkResults') {
                window._artworkWizardHandleResults?.(data);
            }
            else if (data.type === 'artworkImagePicked') {
                window._doorpiSuppressNativeDialogPointer?.(650);
                window._artworkWizardHandlePicked?.(data);
            }
            else if (data.type === 'artworkImagePickCanceled') {
                window._doorpiSuppressNativeDialogPointer?.(650);
            }
            else if (data.type === 'nativeDialogOpened') {
                window._doorpiNativeDialogActive = true;
                window.quarantineDoorpiGamepadActions?.(300);
            }
            else if (data.type === 'nativeDialogReturned') {
                window._doorpiNativeDialogPending = false;
                window._doorpiNativeDialogActive = false;
                window._doorpiSuppressNativeDialogPointer?.(900);
                window.quarantineDoorpiGamepadActions?.(500);
            }
            else if (data.type === 'artworkSelectionApplied') {
                window._artworkWizardHandleApplied?.(data);
            }
            else if (data.type === 'artworkDownloadProgress') {
                window._artworkWizardHandleDownloadProgress?.(data);
            }
            else if (data.type === 'setupFolderAdded') {
                window._setupHandleFolderAdded?.(data.path);
            }
            else if (data.type === 'setupFolderDialogClosed') {
                window._setupHandleFolderDialogClosed?.(data.path || '');
            }
            else if (data.type === 'browsersDetected') {
                window._setupRenderBrowsers?.(data.browsers);
            }
            // 1. Quando o C# manda limpar a grade (Ao iniciar ou resetar)
            else if (data.type === 'clearGamesGrid') {
                window.DoorpiHomeTrophies?.setCard(null);
                if (window.AppStore) window.AppStore.mutations.setBatch('games', []);
            }
            else if (data.type === 'bootstrapStarted') {
                window.DoorpiFirstRunTutorial?.maybeShow?.();
                // showLoadingCards já existe no codebase (usada ao adicionar jogos manualmente)
                if (typeof showLoadingCards === 'function') {
                    showLoadingCards(data.count || 6, 'games');
                }
            }
            // 2. Quando o C# avisa que salvou a imagem estática localmente
            else if (data.type === 'staticSaved') {
                const patch = {};
                if (data.imageType === 'GridStatic') patch.staticVertical = data.newUrl;
                if (data.imageType === 'HorizontalStatic') patch.staticHorizontal = data.newUrl;
                if (data.imageType === 'HeroStatic') patch.staticHero = data.newUrl;
                if (data.imageType === 'LogoStatic') patch.staticLogo = data.newUrl;

                // Avisamos o Store da mudança. O Store avisa o Grid, e a imagem é atualizada sem piscar.
                const hasGame = window.AppStore.queries.hasItem('games', data.gameId)
                    || window.AppStore.queries.isArtworkPending?.('games', data.gameId);
                const hasMedia = window.AppStore.queries.hasItem('media', data.gameId)
                    || window.AppStore.queries.isArtworkPending?.('media', data.gameId);
                const hasStore = window.AppStore.queries.hasItem('stores', data.gameId);

                if (hasGame) {
                    window.AppStore.mutations.patchItem('games', data.gameId, patch);
                    if (data.imageType === 'GridStatic') window._navMenuDataChanged?.('games');
                } else if (hasMedia) {
                    window.AppStore.mutations.patchItem('media', data.gameId, patch);
                    if (data.imageType === 'GridStatic') window._navMenuDataChanged?.('media');
                } else if (hasStore) {
                    window.AppStore.mutations.patchItem('stores', data.gameId, patch);
                    if (data.imageType === 'GridStatic') window._navMenuDataChanged?.('stores');
                }
                window._artworkWizardHandleStaticSaved?.(data);
            }
            else if (data.type === 'clearMediaGrid') {
                if (window.AppStore) window.AppStore.mutations.setBatch('media', []);
                const grid = document.getElementById('mediaGrid');
                if (grid) {
                    const btnAdd = document.getElementById('btnAddMedia');
                    grid.innerHTML = '';
                    if (btnAdd) grid.appendChild(btnAdd);
                }
            }
            else if (data.type === 'currentUserUpdated') {
                const nextUserId = data.currentUserId || data.user?.Id || data.user?.id || '';
                const userChanged = !!nextUserId && String(nextUserId).toLowerCase() !== String(window._doorpiCurrentUserId || '').toLowerCase();
                if (userChanged) {
                    window.newGameIdsThisSession?.clear?.();
                    window.AppStore?.mutations?.clearNewIds?.();
                    document.querySelectorAll('.new-game').forEach(el => el.classList.remove('new-game'));
                }
                const previous = window._doorpiProfile;
                window._doorpiProfile = data.user;
                window._doorpiCurrentUserId = nextUserId;
                window.DoorpiHomeTrophies?.setProfile(nextUserId);
                window._doorpiUserSessionReady = !!nextUserId;
                window.setDoorpiSessionLocked?.(!window._doorpiUserSessionReady);
                window._doorpiIsAdmin = !!data.isAdmin || !!(data.user?.IsAdmin || data.user?.isAdmin);
                window._adminBlockedStoreIds = new Set(data.blockedStoreIds || []);
                window._steamForceAccountSelection = !!data.steamForceAccountSelection;
                window._applyDoorpiTopProfile?.(data.user);
                if (userChanged || ['PhotoBase64','PhotoSourceUrl','AvatarFromGame','GameAvatarUrl','Name']
                    .some(key => previous?.[key] !== data.user?.[key])) {
                    const overlay = document.getElementById('doorpiUserSwitchLogout');
                    if (window._userSwitching && overlay?.dataset.profileId === nextUserId) {
                        const slot = overlay.querySelector('.logout-avatar-slot');
                        if (slot) slot.innerHTML = _userSwitchAvatarHtml(data.user);
                    }
                    if (!userChanged) {
                        const avatar = document.querySelector('.nav-unified-avatar');
                        if (avatar) avatar.innerHTML = window._doorpiProfilePhotoMarkup?.(data.user) || '◎';
                        const name = document.querySelector('.nav-unified-name h2');
                        if (name) name.textContent = data.user?.Name || 'Doorpi';
                    }
                }
                window._navMenuCurrentUserChanged?.(data.user, nextUserId, userChanged);
                if (window._pendingUserSwitchId && String(window._pendingUserSwitchId).toLowerCase() === String(nextUserId || '').toLowerCase()) {
                    closeUserPinPrompt();
                    const picker = document.getElementById('doorpiUserPicker');
                    if (picker) picker.style.display = 'none';
                    document.body.classList.remove('user-picker-open');
                    window._pendingUserSwitchId = '';
                    if (!window._userSwitching) window.DoorpiIntro?.finishHandoff?.();
                    requestAnimationFrame(() => window.updateDoorpiTopClusterVisibility?.());
                }
                window.DoorpiFirstRunTutorial?.maybeShow?.();
                setTimeout(() => window.DoorpiUpdatePrompt?.evaluate?.(), 420);
                if (userChanged && typeof clearHero === 'function') clearHero();
            }
            else if (data.type === 'homeTrophyProgress') {
                window.DoorpiHomeTrophies?.onProgress(data);
            }
            else if (data.type === 'doorpiTrophiesChanged') {
                window.DoorpiHomeTrophies?.onChange(data.profileId);
            }
            else if (data.type === 'systemUpdateStatus') {
                window.DoorpiUpdatePrompt?.setStatus(data);
                window.DoorpiNotifications?.setSystemUpdateStatus?.(data);
                window.DoorpiQuickPanel?.setDoorpiUpdateStatus?.(data);
            }
            else if (data.type === 'windowsUpdateStatus') {
                window.DoorpiNotifications?.setWindowsUpdateStatus?.(data);
                window.DoorpiQuickPanel?.setWindowsUpdateStatus?.(data);
            }
            else if (data.type === 'gpuUpdateStatus') {
                window.DoorpiQuickPanel?.setGpuUpdateStatus?.(data);
                window._navMenuSetGpuUpdateStatus?.(data);
            }
            else if (data.type === 'doorpiNotification') {
                if (data.remove && data.id) {
                    window.DoorpiNotifications?.remove?.(data.id);
                    return;
                }
                if (data.category === 'steamgrid-download-failed') {
                    window.DoorpiNotifications?.notifySteamGridDownloadFailure?.();
                } else if (data.category === 'steamgrid-art-not-found') {
                    window.DoorpiNotifications?.notifySteamGridNotFound?.(data.name || data.gameName || '');
                } else {
                    window.DoorpiNotifications?.upsert?.({
                        id: data.id || `notification-${Date.now()}`,
                        title: data.title || t('notificationsTitle'),
                        message: data.message || '',
                        persistent: !!data.persistent,
                        action: data.action || '',
                        profileId: data.profileId || '',
                    });
                }
            }
            else if (data.type === 'bluetoothStatus') {
                const changed = window.DoorpiBluetoothUI?.setStatus?.(data) !== false;
                if (changed) {
                    window.DoorpiQuickPanel?.setBluetoothStatus?.(data);
                    window._navMenuSetBluetoothStatus?.(data);
                }
            }
            else if (data.type === 'wifiStatus') {
                const changed = window.DoorpiWifiUI?.setStatus?.(data) !== false;
                if (changed) {
                    window.DoorpiQuickPanel?.setWifiStatus?.(data);
                    window._navMenuSetWifiStatus?.(data);
                }
            }
            else if (data.type === 'soundStatus') {
                const changed = window.DoorpiSoundUI?.setStatus?.(data) !== false;
                if (changed) {
                    window.DoorpiQuickPanel?.setSoundStatus?.(data);
                    window._navMenuSetSoundStatus?.(data);
                }
            }
            else if (data.type === 'storageSnapshot') {
                window.DoorpiQuickPanel?.setStorageStatus?.(data);
                window._navMenuSetStorageStatus?.(data);
            }
            else if (data.type === 'storagePrograms') {
                window.DoorpiQuickPanel?.setStoragePrograms?.(data);
                window._navMenuSetStoragePrograms?.(data);
            }
            else if (data.type === 'storageUninstallStatus') {
                window.DoorpiQuickPanel?.setStorageUninstallStatus?.(data);
                window._navMenuSetStorageUninstallStatus?.(data);
                if (data.status === 'completed') window.showDoorpiToast?.('Armazenamento', data.message);
            }
            else if (data.type === 'updateFeaturedCard') {
                // 🔹 Avisa o Store: ele reordena o carrossel E atualiza o hero automaticamente
                if (window.AppStore) window.AppStore.mutations.trackOpened(data.id);
            }
            else if (data.type === 'gameAlreadyRunning') {
                const running = _nonMinimizedRuntimeEntries().find(e =>
                    (e.channel === 'games' || e.kind === 'game') &&
                    (!data.currentGameId || !e.id || e.id === data.currentGameId)
                );
                const payload = running
                    ? _buildClosePayloadFromRuntimeEntry(running)
                    : { id: data.currentGameId || '', url: '', channel: 'games', appType: 'game' };
                window.showSessionConflictPopup?.({
                    closePayload: payload,
                    runningName: running ? _resolveRuntimeEntryName(running) : ''
                });
            }
            else if (data.type === 'storeAlreadyRunning') {
                const running = _nonMinimizedRuntimeEntries().find(e =>
                    (e.channel === 'stores' || e.kind === 'store') &&
                    (!data.currentStoreId || !e.id || e.id === data.currentStoreId)
                );
                const payload = running
                    ? _buildClosePayloadFromRuntimeEntry(running)
                    : { id: data.currentStoreId || '', url: data.currentStoreId || '', channel: 'stores', appType: 'store' };
                window.showSessionConflictPopup?.({
                    closePayload: payload,
                    runningName: running ? _resolveRuntimeEntryName(running) : ''
                });
            }
            else if (data.type === 'sessionConflictPrompt') {
                const payload = {
                    id: data.id || '',
                    url: data.url || '',
                    channel: data.channel || '',
                    appType: data.appType || ''
                };
                window.showSessionConflictPopup?.({
                    closePayload: payload,
                    runningName: data.name || ''
                });
            }
            else if (data.type === 'storeDownloadBlockedBySessions') {
                window.showStoreDownloadSessionConflict?.({
                    storeId: data.storeId || '',
                    url: data.url || '',
                    name: data.name || ''
                });
            }
            else if (data.type === 'gpuUpdaterBlockedBySessions') {
                window.showGpuUpdaterSessionConflict?.({
                    updaterId: data.updaterId || '',
                    name: data.name || ''
                });
            }
            else if (data.type === 'adminPolicyBlocked') {
                const title = data.kind === 'admin-delete'
                    ? (typeof t === 'function' ? t('adminDeleteBlockedTitle', 'Conta administradora') : 'Conta administradora')
                    : (typeof t === 'function' ? t('adminBlockedTitle', 'Bloqueado pelo administrador') : 'Bloqueado pelo administrador');
                const subtitle = data.kind === 'admin-delete'
                    ? (typeof t === 'function' ? t('adminDeleteBlockedSubtitle', 'A conta administradora não pode ser removida.') : 'A conta administradora não pode ser removida.')
                    : (typeof t === 'function' ? t('adminBlockedSubtitle', 'Esta loja foi privada para esta conta.') : 'Esta loja foi privada para esta conta.');
                window.showDoorpiToast?.(title, subtitle);
            }
            else if (data.type === 'gameFocusFallbackPrompt') {
                window.showGameFocusFallbackPopup?.({
                    id: data.id || '',
                    name: data.name || data.gameName || ''
                });
            }
            else if (data.type === 'gameHungRestorePrompt') {
                window.showGameFocusFallbackPopup?.({
                    id: data.id || '',
                    name: data.name || data.gameName || '',
                    mode: 'hung'
                });
            }
            else if (data.type === 'hideGameFocusFallbackPrompt') {
                window.hideGameFocusFallbackPopup?.(false);
            }
            else if (data.type === 'updateLoadingText') {
                if (window.isGlobalLoading) {
                    showGlobalLoading(data.title, data.subtitle);
                }
            }
            else if (data.type === 'foldersList') {
                cachedFolders = data.folders;
                renderFolderList(cachedFolders);
            }
            else if (data.type === 'hideLoading' || data.type === 'hideSystemLoading') {
                hideGlobalLoading();
                isFolderOperationInProgress = false;

               
                window.setInlineScanStatus?.(false);
            }
            else if (data.type === 'usersList') {
                // A lista de perfis já é uma tela interativa completa. Mantê-la
                // sob o estado global de loading fazia o controle parecer travado
                // até outro evento assíncrono liberar a navegação.
                hideGlobalLoading();
                window._doorpiIntroInputBlockUntil = 0;
                window._doorpiUsers = data.users || [];
                window._doorpiUserSessionReady = data.sessionActive === true;
                window._doorpiCurrentUserId = window._doorpiUserSessionReady
                    ? (data.currentUserId || '')
                    : '';
                window.DoorpiHomeTrophies?.setProfile(window._doorpiCurrentUserId);
                window.setDoorpiSessionLocked?.(!window._doorpiUserSessionReady);
                showUserPicker(data.users || [], !!data.requireSelection);
            }
            else if (data.type === 'closeNavMenu') {
                window.closeNavMenu?.();
            }
            else if (data.type === 'usersData') {
                window._doorpiUsers = data.users || [];
                window._doorpiCurrentUserId = data.currentUserId || '';
                window._doorpiUsersDataReady?.(window._doorpiUsers, window._doorpiCurrentUserId);
            }
            else if (data.type === 'userPinRejected') {
                const shown = setUserPinError(t('pinPromptInvalid'), true);
                if (!shown) {
                    window._pendingUserSwitchId = '';
                    window.showDoorpiToast?.(t('pinPromptInvalid'), '');
                }
            }
            else if (data.type === 'userPinRecoveryRejected') {
                const shown = setUserPinRecoveryError(t(data.reason || 'pinRecoveryFailed'));
                if (!shown) {
                    window._pendingUserSwitchId = '';
                    window.showDoorpiToast?.(t(data.reason || 'pinRecoveryFailed'), '');
                }
            }
            else if (data.type === 'setupUsersSaved') {
                _handleSetupUsersSaved(data);
            }
            else if (data.type === 'steamGridKeyInput') {
                if (data.reason === 'steamGridKeyOpenFailed') _finishSteamGridKeyPage(data.requestId);
                _handleSetupSteamGridInput(data);
                window._handleAccountSteamGridMessage?.(data);
            }
            else if (data.type === 'steamGridKeySaved') {
                window._handleAccountSteamGridMessage?.(data);
            }
            else if (data.type === 'clipboardText') {
                if (data.text?.trim()) {
                    const clipboardText = data.text.trim();
                    if (window._profilePhotoPickerHandleClipboard?.(clipboardText)) {
                        return;
                    }
                    if (window._artworkWizardHandleClipboard?.(clipboardText)) {
                        return;
                    }
                    if (window._isPastingWebAppUrl) {
                        window._isPastingWebAppUrl = false;
                        const input = document.getElementById('webAppUrlInput');
                        if (input) {
                            input.value = data.text.trim();
                            setTimeout(() => document.getElementById('btnAddWebApp')?.focus(), 80);
                        }
                    }
                    else if (window._isPastingExtensionUrl || (document.getElementById('navExtUrlInput') && data.text.includes('chromewebstore'))) {
                        window._isPastingExtensionUrl = false;
                        const candidate = data.extensionCandidate || { url: clipboardText };
                        candidate.url = candidate.url || clipboardText;
                        if (typeof window._showNavExtensionInstallCandidate === 'function') {
                            window._showNavExtensionInstallCandidate(candidate);
                        } else {
                            const input = document.getElementById('navExtUrlInput');
                            if (input) input.value = clipboardText;
                        }
                    }
                }
            }
            else if (data.type === 'webAppBrowserUrlCaptured') {
                const url = (data.url || '').trim();
                if (url) {
                    window._suppressNextMediaAppClosedFocus = true;
                    if (data.target === 'profilePhoto') {
                        window._profilePhotoPickerSetUrl?.(url);
                        return;
                    }
                    if (data.target === 'historyArtwork') {
                        window._artworkWizardSetUrl?.(url);
                        return;
                    }
                    if (data.target === 'gameTrailer') {
                        window._editTrailerBrowserUrlResult?.(url);
                        return;
                    }
                    const input = document.getElementById('webAppUrlInput');
                    if (input) {
                        input.value = url;
                        input.dispatchEvent(new Event('input', { bubbles: true }));
                        setTimeout(() => document.getElementById('btnAddWebApp')?.focus(), 120);
                    }
                }
            }
            else if (data.type === 'webAppBrowserCaptureCanceled') {
                window._suppressNextMediaAppClosedFocus = true;
                if (data.target === 'profilePhoto') {
                    setTimeout(() => window._profilePhotoPickerFocusUrl?.(), 180);
                    return;
                }
                if (data.target === 'historyArtwork') {
                    setTimeout(() => window._artworkWizardFocusUrl?.(), 180);
                    return;
                }
                if (data.target === 'gameTrailer') {
                    setTimeout(() => document.getElementById('editTrailerSearchBtn')?.focus?.(), 180);
                    return;
                }
                setTimeout(() => {
                    const target =
                        document.getElementById('btnWebAppBrowser') ||
                        document.getElementById('webAppUrlInput') ||
                        document.getElementById('btnAddWebApp');
                    target?.focus?.();
                }, 180);
            }
            else if (data.type === 'gameLaunching') {
                if (window._doorpiGameReturnFocusTimer) {
                    clearTimeout(window._doorpiGameReturnFocusTimer);
                    window._doorpiGameReturnFocusTimer = 0;
                }
                window._doorpiPendingGameReturnFocus = false;
                window._doorpiGameLaunchFocusState = {
                    descriptor: window._navMenuCaptureGameReturnFocus?.() || null,
                    restored: false
                };
                window._doorpiSuppressClosedGameRuntimeUntil = 0;
                window._isExternalAppRunning = true;
                window.stopHomeFeatureTrailer?.({ resumeAudio: false });
                window._stopSystemAudio();
                window.isMediaAppActive = true;

                const reason = data.reason || '';
                const launchKind = reason.startsWith('store') ? 'store' : (reason === 'app' ? 'app' : 'game');
                const isRestore = reason === 'restore' || reason === 'storeRestore';
                GameLaunchOverlay.show(data.gameName, data.heroImage, data.gridImage, isRestore, launchKind);
            }
            else if (data.type === 'gpuUpdaterRestarting') {
                window._isExternalAppRunning = true;
                window._stopSystemAudio();
                window.isMediaAppActive = true;
                GameLaunchOverlay.showGpuRestarting?.(data);
                requestAnimationFrame(() => requestAnimationFrame(() => {
                    postToHost({ action: 'gpuUpdaterRestartNoticeRendered' });
                }));
            }
            else if (data.type === 'gpuUpdaterSessionEnded') {
                window._isExternalAppRunning = false;
                window._isDoorpiFocused = true;
                window.isMediaAppActive = false;
                window.isGameLaunchActive = false;
                GameLaunchOverlay.hide();
                window._startSystemAudio(true);
            }
            else if (data.type === 'gpuUpdaterDoorpiActivated') {
                // O clique que trouxe o Doorpi para frente deve apenas restaurar o foco.
                // Confirmacoes disparadas pela navegacao usam HTMLElement.click() e nao
                // sao eventos confiaveis, portanto continuam liberadas durante a guarda.
                window._gpuUpdaterPointerGuardUntil = Date.now() + 350;
            }
            else if (data.type === 'storeTransition') {
                window._isExternalAppRunning = true;
                window._stopSystemAudio();
                window.isMediaAppActive = true;
                GameLaunchOverlay.showStoreTransition(data);
            }
            else if (data.type === 'storeTransitionDone') {
                const launchOverlay = document.getElementById('gameLaunchOverlay');
                if (launchOverlay?.classList.contains('store-transition-visible')) {
                    GameLaunchOverlay.hide();
                }
            }
            else if (data.type === 'executionLock') {
                if (window._doorpiClosingGame === true ||
                    Date.now() < (window._doorpiSuppressClosedGameRuntimeUntil || 0)) return;
                if (Date.now() < (window._doorpiOfficialReturnSuppressUntil || 0)) {
                    GameLaunchOverlay.hide();
                    return;
                }
                const hydrated = _hydrateExecutionLockPayload(data);
                const launchOverlay = document.getElementById('gameLaunchOverlay');
                const isVisibleExecution = !!(launchOverlay &&
                    launchOverlay.classList.contains('visible') &&
                    launchOverlay.classList.contains('execution-lock-visible'));
                const hasActionableIdentity = !!(hydrated?.id || hydrated?.url);
                if (!hasActionableIdentity) {
                    return;
                }
                const hasVisualContext = !!(hydrated.heroImage || hydrated.gridImage);
                const hasIdentity = !!(hydrated.id || hydrated.url || hydrated.kind || hydrated.channel);
                const currentLock = window._lastExecutionLockData || {};
                const currentTargetKey = _executionTargetKey(currentLock);
                const incomingTargetKey = _executionTargetKey(hydrated);
                const isSameTargetVisible =
                    isVisibleExecution &&
                    !!currentTargetKey &&
                    !!incomingTargetKey &&
                    currentTargetKey === incomingTargetKey;
                if (isVisibleExecution &&
                    currentTargetKey &&
                    incomingTargetKey &&
                    currentTargetKey !== incomingTargetKey) {
                    // Overlay já está estável para uma sessão; ignoramos troca tardia
                    // para evitar flicker/alternância de contexto em Alt+Tab repetido.
                    return;
                }
                if (isVisibleExecution && !hasVisualContext && hasIdentity && window._lastExecutionLockData) {
                    return;
                }
                if (isVisibleExecution &&
                    currentTargetKey &&
                    incomingTargetKey &&
                    currentTargetKey === incomingTargetKey) {
                    if (!hydrated.heroImage && currentLock.heroImage) hydrated.heroImage = currentLock.heroImage;
                    if (!hydrated.gridImage && currentLock.gridImage) hydrated.gridImage = currentLock.gridImage;
                    if (!hydrated.name && currentLock.name) hydrated.name = currentLock.name;
                }
                if (isSameTargetVisible &&
                    (hydrated.kind || '') === (currentLock.kind || '') &&
                    (hydrated.channel || '') === (currentLock.channel || '') &&
                    (hydrated.appType || '') === (currentLock.appType || '') &&
                    (hydrated.name || '') === (currentLock.name || '') &&
                    (hydrated.heroImage || '') === (currentLock.heroImage || '') &&
                    (hydrated.gridImage || '') === (currentLock.gridImage || '')) {
                    if (data.focusActions === true) {
                        GameLaunchOverlay.focusExecutionLockActions?.();
                    }
                    return;
                }
                const currentIsGame = currentLock.channel === 'games' || currentLock.kind === 'game';
                const incomingIsGame = hydrated.channel === 'games' || hydrated.kind === 'game';
                if (isVisibleExecution && currentIsGame && !incomingIsGame && _hasActiveGameRuntimeSession()) {
                    return;
                }
                window._isExternalAppRunning = true;
                window._stopSystemAudio();
                window.isMediaAppActive = true;
                _clearExecutionOverlayCloseTimer();
                _ensureExecutionOverlayRefreshLoop();
                window._lastExecutionLockData = {
                    kind: hydrated.kind || '',
                    channel: hydrated.channel || '',
                    id: hydrated.id || '',
                    url: hydrated.url || '',
                    appType: hydrated.appType || '',
                    name: hydrated.name || '',
                    heroImage: hydrated.heroImage || '',
                    gridImage: hydrated.gridImage || ''
                };
                window._executionOverlayVisualKey = _executionOverlayVisualKeyFor(window._lastExecutionLockData);
                GameLaunchOverlay.showExecutionLock(hydrated);
            }
            else if (data.type === 'executionLockCleared') {
                _clearExecutionOverlayCloseTimer();
                if (window._doorpiClosingGame === true) {
                    window._lastExecutionLockData = null;
                    window._executionOverlayVisualKey = '';
                    return;
                }
                // O monitor de GPU possui o ciclo de vida deste lock. Um clear
                // generico pode chegar durante trocas de janela, mas somente o
                // evento gpuUpdaterSessionEnded deve desmontar sua interface.
                if (_isGpuUpdaterExecutionLockOwned()) return;
                if (_hasAnyRuntimeSession()) {
                    _ensureExecutionOverlayRefreshLoop();
                    _refreshExecutionOverlayFromRuntime();
                    return;
                }
                // Nunca manter overlay "órfão": limpa a UI atual e só volta
                // para EM EXECUÇÃO quando houver nova confirmação oficial do host.
                window.isMediaAppActive = false;
                GameLaunchOverlay.hide();
                requestAnimationFrame(_restorePendingGameReturnFocus);

                window._lastExecutionLockData = null;
                window._executionOverlayVisualKey = '';
                _stopExecutionOverlayRefreshLoop();
            }
            else if (data.type === 'officialReturnToDoorpi') {
                _clearExecutionOverlayCloseTimer();
                window._doorpiOfficialReturnSuppressUntil = Date.now() + 2000;
                window.isMediaAppActive = false;
                window.isGameLaunchActive = false;
                window._doorpiGameInputSuppressedUntil = 0;
                window._lastExecutionLockData = null;
                window._executionOverlayVisualKey = '';
                GameLaunchOverlay.hide();
                _stopExecutionOverlayRefreshLoop();
                requestAnimationFrame(_restorePendingGameReturnFocus);
                // The native windowFocused event owns the single focus handoff.
            }
            else if (data.type === 'storeSessionReturnedToDoorpi') {
                const addModal = document.getElementById('addGameContainer');
                const modalVisible = !!(addModal && addModal.style.display !== 'none');
                if (window.isModalOpen || modalVisible) {
                    closeModal();
                }
                window.hideStoreSessionMenu?.();
                requestAnimationFrame(() => window.focusFeaturedCard?.());
            }
            else if (data.type === 'userSwitchStart') {
                const hadInteractiveSession = window._doorpiUserSessionReady === true &&
                    !!String(window._doorpiCurrentUserId || '').trim();
                const transitionMode = data.mode === 'delete'
                    ? 'delete'
                    : (hadInteractiveSession && data.mode === 'switch' ? 'switch' : 'initial');
                window._doorpiUserSessionReady = false;
                _userSwitchFadeOut({ ...data, mode: transitionMode });
            }
            else if (data.type === 'userSwitchComplete') {
                _userSwitchFadeIn(data);
                setTimeout(() => window.DoorpiUpdatePrompt?.evaluate?.(), 520);
            }

            else if (data.type === 'gameLaunchFailed') {
                const shouldMuteDoorpiAudio = _readDoorpiAudioMuteFlag(
                    data,
                    window.DoorpiRuntimeState.running.length > 0
                );
                window.isGameLaunchActive = false;
                window._doorpiGameInputSuppressedUntil = 0;
                window.isMediaAppActive = false;
                GameLaunchOverlay.setError(data.gameName, data.reason);
                window._syncSystemAudioFromRuntime(shouldMuteDoorpiAudio);
            }
            else if (data.type === 'gameCloseRequestedFromDoorpi') {
                _clearExecutionOverlayCloseTimer();
                window._doorpiFocusRecoveryToken = Number(window._doorpiFocusRecoveryToken || 0) + 1;
                if (window._doorpiGameReturnFocusTimer) {
                    clearTimeout(window._doorpiGameReturnFocusTimer);
                    window._doorpiGameReturnFocusTimer = 0;
                }
                window._doorpiPendingGameReturnFocus = false;
                window._doorpiReturnFocusToken = Number(window._doorpiReturnFocusToken || 0) + 1;
                window._doorpiGameLaunchFocusState = { descriptor: null, restored: true };
                window._doorpiClosingGame = true;
                window._doorpiGameReturnFocusInProgress = false;
                window.DoorpiRuntimeState.running = (window.DoorpiRuntimeState.running || [])
                    .filter(entry => entry?.channel !== 'games' && entry?.kind !== 'game');
                _syncWebAppConflictEntryFromRuntime();
                refreshRuntimeCards();
                window.isGameLaunchActive = true;
                window._doorpiGameInputSuppressedUntil = performance.now() + 15000;
                window.isMediaAppActive = true;
                window._isExternalAppRunning = true;
                window._stopSystemAudio();
                window.resetDoorpiGamepadInputState?.();
                const closeVisual = window._doorpiGetGameCloseVisualContext?.() || {};
                const previousLock = window._lastExecutionLockData || {};
                window._lastExecutionLockData = null;
                window._executionOverlayVisualKey = '';
                GameLaunchOverlay.showGameClosing?.({
                    ...data,
                    ...closeVisual,
                    gridImage: data.gridImage || closeVisual.gridImage || previousLock.gridImage || '',
                    heroImage: data.heroImage || closeVisual.heroImage || previousLock.heroImage || ''
                });
                _stopExecutionOverlayRefreshLoop();
            }
            else if (data.type === 'gameCloseCompletedFromDoorpi') {
                window._doorpiClosingGame = false;
                window._doorpiFocusRecoveryToken = Number(window._doorpiFocusRecoveryToken || 0) + 1;
                window._doorpiOfficialReturnSuppressUntil = Date.now() + 1800;
                window._doorpiGameInputSuppressedUntil = 0;
                window.isGameLaunchActive = false;
                window._doorpiGameReturnFocusInProgress = true;
                window._lastExecutionLockData = null;
                window._executionOverlayVisualKey = '';
                window.DoorpiRuntimeState.running = (window.DoorpiRuntimeState.running || [])
                    .filter(entry => entry?.channel !== 'games' && entry?.kind !== 'game');
                _syncWebAppConflictEntryFromRuntime();
                refreshRuntimeCards();
                window.isMediaAppActive = _hasAnyRuntimeSession();
                window._syncSystemAudioFromRuntime(window.isMediaAppActive);
                window.resetDoorpiGamepadInputState?.();
                GameLaunchOverlay.hide();
                _stopExecutionOverlayRefreshLoop();
                if (window.isMediaAppActive) {
                    window._refreshExecutionOverlayFromRuntime?.();
                    window._doorpiGameReturnFocusInProgress = false;
                    return;
                }
                const activeElement = document.activeElement;
                const closingOverlay = document.getElementById('gameLaunchOverlay');
                const hasUsableFocus = activeElement &&
                    activeElement !== document.body &&
                    activeElement !== document.documentElement &&
                    !closingOverlay?.contains(activeElement) &&
                    typeof activeElement.focus === 'function' &&
                    activeElement.offsetParent !== null;
                if (hasUsableFocus) {
                    // O usuário pode continuar navegando enquanto o processo
                    // termina. Preserva o foco atual em vez de voltar ao card inicial.
                    window._doorpiGameReturnFocusInProgress = false;
                    return;
                }
                const restoreHomeFocus = (attempt = 0) => {
                    requestAnimationFrame(() => {
                        if (window._doorpiClosingGame || window.isMediaAppActive) {
                            window._doorpiGameReturnFocusInProgress = false;
                            return;
                        }
                        const currentFocus = document.activeElement;
                        const currentOverlay = document.getElementById('gameLaunchOverlay');
                        const hasCurrentFocus = currentFocus &&
                            currentFocus !== document.body &&
                            currentFocus !== document.documentElement &&
                            !currentOverlay?.contains(currentFocus) &&
                            typeof currentFocus.focus === 'function' &&
                            currentFocus.offsetParent !== null;
                        if (hasCurrentFocus) {
                            window._doorpiGameReturnFocusInProgress = false;
                            return;
                        }
                        const restoredCard = window._doorpiRestoreGameCloseReturnFocus?.() === true;
                        const focused = restoredCard ||
                            window.DoorpiNavigation?.focusRegion('home', 0) === true;
                        if (focused) {
                            window._doorpiGameReturnFocusInProgress = false;
                            return;
                        }
                        if (attempt < 20) {
                            setTimeout(() => restoreHomeFocus(attempt + 1), 50);
                            return;
                        }
                        window.focusFeaturedCard?.();
                        window._doorpiGameReturnFocusInProgress = false;
                    });
                };
                setTimeout(() => restoreHomeFocus(), 220);
            }
            else if (data.type === 'gameProcessClosed') {
                _clearExecutionOverlayCloseTimer();
                window._doorpiFocusRecoveryToken = Number(window._doorpiFocusRecoveryToken || 0) + 1;
                if (window._doorpiGameReturnFocusTimer) {
                    clearTimeout(window._doorpiGameReturnFocusTimer);
                    window._doorpiGameReturnFocusTimer = 0;
                }
                window._doorpiReturnFocusToken = Number(window._doorpiReturnFocusToken || 0) + 1;
                window._doorpiPendingGameReturnFocus = false;
                window._doorpiGameLaunchFocusState = { descriptor: null, restored: true };
                window._doorpiGameReturnFocusInProgress = true;
                window._doorpiClosingGame = false;
                window._doorpiSuppressClosedGameRuntimeUntil = Date.now() + 1800;
                window._doorpiOfficialReturnSuppressUntil = Date.now() + 1800;
                window.DoorpiRuntimeState.running = (window.DoorpiRuntimeState.running || [])
                    .filter(entry => entry?.channel !== 'games' && entry?.kind !== 'game');
                _syncWebAppConflictEntryFromRuntime();
                refreshRuntimeCards();
                if (_hasAnyRuntimeSession()) {
                    window.isMediaAppActive = true;
                    window._refreshExecutionOverlayFromRuntime?.();
                    window._doorpiGameReturnFocusInProgress = false;
                    return;
                }
                window.isGameLaunchActive = false;
                window._doorpiGameInputSuppressedUntil = 0;
                window.isMediaAppActive = false;
                window._lastExecutionLockData = null;
                window._executionOverlayVisualKey = '';
                window._syncSystemAudioFromRuntime(false);
                GameLaunchOverlay.hideExecutionLock?.();
                GameLaunchOverlay.hide();
                _stopExecutionOverlayRefreshLoop();
                window.resetDoorpiGamepadInputState?.();

                if (window.isNavMenuOpen) window.closeNavMenu?.();
                const restoreHomeCarousel = (attempt = 0) => {
                    requestAnimationFrame(() => {
                        const menuTransitioning = window.isNavMenuOpen ||
                            document.body.classList.contains('nav-menu-closing');
                        if (menuTransitioning && attempt < 30) {
                            setTimeout(() => restoreHomeCarousel(attempt + 1), 50);
                            return;
                        }
                        const currentFocus = document.activeElement;
                        const launchOverlay = document.getElementById('gameLaunchOverlay');
                        const hasCurrentHomeFocus = currentFocus &&
                            currentFocus !== document.body &&
                            currentFocus !== document.documentElement &&
                            !launchOverlay?.contains(currentFocus) &&
                            currentFocus.offsetParent !== null &&
                            window.DoorpiNavigation?.getRegionId(currentFocus) != null;
                        if (hasCurrentHomeFocus) {
                            window._doorpiGameReturnFocusInProgress = false;
                            return;
                        }
                        const focused = !menuTransitioning &&
                            window.DoorpiNavigation?.focusRegion('home', 0) === true;
                        if (focused) {
                            window._doorpiGameReturnFocusInProgress = false;
                            return;
                        }
                        if (attempt < 30) {
                            setTimeout(() => restoreHomeCarousel(attempt + 1), 50);
                            return;
                        }
                        window.focusFeaturedCard?.();
                        window._doorpiGameReturnFocusInProgress = false;
                    });
                };
                restoreHomeCarousel();
            }
            else if (data.type === 'gameLaunchDone') {
                if (window._doorpiClosingGame === true) return;
                window.isGameLaunchActive = false;
                window._doorpiGameInputSuppressedUntil = 0;
                const hasGpuUpdaterSession = (window.DoorpiRuntimeState?.running || []).some(entry =>
                    entry?.kind === 'gpuUpdater' ||
                    entry?.appType === 'gpuUpdater' ||
                    entry?.channel === 'gpu') || _isGpuUpdaterExecutionLockOwned();
                const shouldMuteDoorpiAudio = _readDoorpiAudioMuteFlag(
                    data,
                    window.DoorpiRuntimeState.running.length > 0
                );
                window._syncSystemAudioFromRuntime(shouldMuteDoorpiAudio);
                const launchOverlay = document.getElementById('gameLaunchOverlay');
                const isExecutionLockVisible = !!(launchOverlay &&
                    launchOverlay.classList.contains('visible') &&
                    launchOverlay.classList.contains('execution-lock-visible'));
                if (!hasGpuUpdaterSession &&
                    !isExecutionLockVisible &&
                    !launchOverlay?.classList.contains('store-transition-visible')) {
                    GameLaunchOverlay.hide();
                    requestAnimationFrame(_restorePendingGameReturnFocus);
                }
                // Focus is restored by windowFocused after the native window is
                // active. gameLaunchDone also arrives while the game is still
                // running, so it must not move focus on its own.
            }
            else if (document.getElementById('doorpiExtensionsManager')?.style.display !== 'none' && document.getElementById('extensionUrlInput')) {
                const input = document.getElementById('extensionUrlInput');
                input.value = data.text.trim();

                const btnInstall = document.getElementById('btnInstallExtension');
                if (btnInstall) {
                    // Tenta focar imediatamente
                    btnInstall.focus();

                    // Força o foco exatamente após o fechamento da janela da loja (que leva 1800ms)
                    setTimeout(() => {
                        if (document.getElementById('doorpiExtensionsManager')?.style.display !== 'none') {
                            btnInstall.focus();
                        }
                    }, 1900);

                    // Margem de segurança extra para casos onde o PC demore a renderizar o retorno
                    setTimeout(() => {
                        if (document.getElementById('doorpiExtensionsManager')?.style.display !== 'none') {
                            btnInstall.focus();
                        }
                    }, 2300);
                } else {
                    input.focus();
                }
            }



            window._mediaHandleMessage?.(data);
            window._storesHandleMessage?.(data);
            window._emulatorsHandleMessage?.(data);

            if ((data.type === 'libraryRevalidated' || data.type === 'newGamesDetected') && Array.isArray(data.games)) {
                const autoAddedGames = data.games.filter(g => g.autoAdded);
                autoAddedGames.forEach(game => {
                    const id = game.LaunchUrl || game.launchUrl || game.Path || game.path;
                    if (id) {
                        window.newGameIdsThisSession?.add(id);
                        window.AppStore?.mutations?.markNew?.(id);
                    }
                });
                if (autoAddedGames.length > 0) window._navMenuDataChanged?.('games');
            }
            else if (data.type === 'storeAutoAddSettings' && data.storeAutoAdd) {
                window._storeAutoAddSettings = data.storeAutoAdd;
            }
        } catch (e) { console.error('[bridge] Erro:', e); }
    });
    function recoverGlobalFocus() {
        const executionOverlay = document.getElementById('gameLaunchOverlay');
        if (executionOverlay?.classList.contains('visible') &&
            executionOverlay.classList.contains('execution-lock-visible')) {
            GameLaunchOverlay.focusExecutionLockActions?.();
            return;
        }
        const userPicker = document.getElementById('doorpiUserPicker');
        if (userPicker?.style.display !== 'none' &&
            document.body.classList.contains('user-picker-open') &&
            typeof userPicker._doorpiFocusInitialCard === 'function') {
            userPicker._doorpiFocusInitialCard('auto');
            return;
        }
        // 1. Prioridade: Se tem um Modal de Adicionar aberto, foca nos botões dele
        if (window.isModalOpen) {
            const btn = document.querySelector('#btnAddWebApp') || document.querySelector('#btnConfirmAdd') || document.querySelector('#btnConfirmAddMedia');
            if (btn && btn.style.display !== 'none') { btn.focus(); return; }
        }

        // 2. Prioridade: Se o usuário estiver na tela principal (jogos, mídia ou lojas)
        if (window.DoorpiNavigation && !window.isDoorpiOverlayOpen?.())
            return window.DoorpiNavigation.enter('home');
        const currentTab = (typeof window.getCurrentHomeTab === 'function') ? window.getCurrentHomeTab() : 'games';
        const gridId = typeof window.getHomeGridId === 'function'
            ? window.getHomeGridId(currentTab)
            : (currentTab === 'media' ? 'mediaGrid' : 'gameGrid');
        const grid = document.getElementById(gridId);

        if (grid) {
            window.syncFeaturedCardArt?.(grid);
            const target = grid.querySelector('.card.featured')
                || grid.querySelector('.store-card')
                || grid.querySelector('.card:not(.add-card)')
                || grid.querySelector('.card.add-card');
            if (target) {
                target.focus();
                return;
            }
        }

        // 3. Fallback: Qualquer coisa clicável na tela
        const fallback = document.querySelector('button, [tabindex="0"]');
        if (fallback) fallback.focus();
    }
    function scheduleDoorpiFocusRecovery() {
        const recoveryToken = Number(window._doorpiFocusRecoveryToken || 0) + 1;
        window._doorpiFocusRecoveryToken = recoveryToken;
        const delays = [0, 80, 220, 520];
        delays.forEach(delay => {
            setTimeout(() => {
                if (window._doorpiFocusRecoveryToken !== recoveryToken) return;
                if (window._vkbIsOpen) return;
                if (window._doorpiGameReturnFocusInProgress === true) return;
                if (Date.now() < (window._doorpiOfficialReturnSuppressUntil || 0)) return;
                if (window.isMediaAppActive || window.isGameLaunchActive) return;
                const active = document.activeElement;
                const hasUsefulFocus = active &&
                    active !== document.body &&
                    active !== document.documentElement &&
                    typeof active.focus === 'function' &&
                    active.offsetParent !== null;
                if (!hasUsefulFocus) recoverGlobalFocus();
            }, delay);
        });
    }
    function postToHost(payload) {

        // Lista de ações que cortam o som na hora (excluídos 'launch' e 'launchMediaApp')
        const muteActions = [
            'enterDesktopMode',
            'openTaskbarSettings',
            'openSignInOptions',
            'suspendSystem',
            'shutdownSystem',
            'restartSystem'
        ];

        if (payload && muteActions.includes(payload.action)) {
            window._stopSystemAudio();
        }

        window.chrome?.webview?.postMessage(JSON.stringify(payload));
    }

    requestAnimationFrame(() => postToHost({ action: 'requestDisplaySettings' }));

    function escapeHtml(value) {
        return String(value ?? '').replace(/[&<>"']/g, ch => ({
            '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#039;'
        }[ch]));
    }

    function ensureDoorpiOverlayStyles() {
        if (document.getElementById('doorpiOverlayStyles')) return;
        const s = document.createElement('style');
        s.id = 'doorpiOverlayStyles';
        s.textContent = `

    .doorpi-power-row {
        display: flex; align-items: center; justify-content: center;
        gap: calc(14 * var(--doorpi-shell-unit)); flex-wrap: wrap;
        margin-top: 0;
        padding: calc(8 * var(--doorpi-shell-unit)) calc(14 * var(--doorpi-shell-unit));
        background: #ffffff05;
        border: 1px solid #ffffff12;
        border-radius: var(--doorpi-shell-radius);
    }
    .doorpi-power-sep {
        width: 1px; height: 22px;
        background: rgba(255,255,255,0.1);
        margin: 0 2px; flex-shrink: 0;
    }
    .doorpi-power-btn {
        background: none; border: 1px solid transparent; border-radius: 9px;
        color: var(--doorpi-shell-muted); padding: calc(9 * var(--doorpi-shell-unit)) calc(12 * var(--doorpi-shell-unit));
        display: flex; align-items: center; gap: 7px;
        cursor: pointer; outline: none; font: inherit;
        font-size: max(16px, calc(17 * var(--doorpi-shell-unit))); font-weight: 500;
        letter-spacing: 0.02em;
        transition: all 0.16s cubic-bezier(0.25, 1, 0.5, 1);
    }
    .doorpi-power-btn svg { width:calc(21 * var(--doorpi-shell-unit)); height:calc(21 * var(--doorpi-shell-unit)); flex-shrink:0; stroke-width:1.8; }
    .doorpi-power-btn:hover, .doorpi-power-btn:focus {
        background:var(--doorpi-shell-focus-fill); border-color:var(--doorpi-shell-focus);
        color:var(--doorpi-shell-ink); box-shadow:0 0 0 2px var(--doorpi-shell-focus); transform:translateY(-1px);
    }
    .doorpi-power-btn.p-danger:hover, .doorpi-power-btn.p-danger:focus {
        background: rgba(255,65,65,0.12); border-color: rgba(255,95,95,0.28);
        color: #ff8585;
    }
        .doorpi-user-overlay, .doorpi-manager-overlay {
            position: fixed; inset: 0; z-index: 9200;
            background:
                radial-gradient(ellipse at 80% -18%, rgba(255,255,255,0.095), transparent 38%),
                radial-gradient(ellipse at -14% 112%, rgba(125,155,210,0.135), transparent 42%),
                rgba(8, 9, 20, 0.55);
            backdrop-filter: blur(30px) saturate(1.36);
            -webkit-backdrop-filter: blur(30px) saturate(1.36);
            display: flex; align-items: center; justify-content: center;
            padding: clamp(24px, 5vw, 60px); box-sizing: border-box;
            animation: doorpiOverlayFadeIn var(--doorpi-shell-motion-feedback) ease-out forwards;
        }
        .doorpi-user-overlay {
            overflow: hidden;
            background:radial-gradient(ellipse at 85% 15%, #454569 0%, transparent 52%),
                linear-gradient(115deg, #171b35, #0b1022);
            animation:none;
            backdrop-filter: none;
            -webkit-backdrop-filter: none;
            color: var(--doorpi-shell-ink);
        }
        .doorpi-user-overlay::before {
            content:''; position:absolute; inset:0; pointer-events:none;
            background:linear-gradient(115deg, transparent 52%, #b9b2ed12 52.1%, transparent 72%);
        }
        body.user-picker-open #doorpiIntroAmbient {
            background:radial-gradient(ellipse at 85% 15%, #454569 0%, transparent 52%),
                linear-gradient(115deg, #171b35, #0b1022);
        }
        body.user-picker-open #doorpiIntroAmbient::before {
            content:''; position:absolute; inset:0; pointer-events:none;
            background:linear-gradient(115deg, transparent 52%, #b9b2ed12 52.1%, transparent 72%);
        }
        body.doorpi-intro-handoff-active .doorpi-user-overlay::before { content:none; }
        body.user-picker-open #doorpiIntroAmbient .doorpi-intro-ambient-blob { visibility:hidden; }
        /* No foreground light layer: the intro owns the entire handoff backdrop. */
        .doorpi-user-overlay.doorpi-intro-handoff {
            background: transparent !important;
            background-image: none !important;
            backdrop-filter: none !important;
            -webkit-backdrop-filter: none !important;
            animation: none !important;
            opacity: 1 !important;
        }
        body.doorpi-intro-handoff-active .doorpi-user-overlay {
            background: transparent !important;
            background-image: none !important;
            backdrop-filter: none !important;
            -webkit-backdrop-filter: none !important;
            animation: none !important;
            opacity: 1 !important;
        }
        body.doorpi-intro-handoff-active .doorpi-user-overlay .doorpi-user-panel {
            animation: none !important;
            filter: none !important;
            opacity: 1 !important;
        }
        .doorpi-user-overlay.doorpi-switching-out .doorpi-user-panel,
        body.doorpi-intro-handoff-active .doorpi-user-overlay.doorpi-switching-out .doorpi-user-panel {
            animation: none !important;
            opacity: 0 !important;
            visibility: hidden;
            transform: scale(.985);
            pointer-events: none;
            transition: opacity var(--doorpi-shell-motion-feedback) ease !important;
        }
        body.doorpi-session-transition .doorpi-user-overlay.doorpi-switching-out .doorpi-user-panel {
            opacity: 0 !important;
            visibility: hidden !important;
            transition: none !important;
        }
        body.doorpi-intro-handoff-active .doorpi-user-overlay,
        body.doorpi-intro-handoff-active .doorpi-user-overlay * {
            filter: none !important;
        }
        @keyframes doorpiOverlayFadeIn {
            from { opacity: 0; }
            to { opacity: 1; }
        }

        .doorpi-user-panel {
            --doorpi-user-avatar-size: clamp(185px, min(13.2vw, 25vh), 260px);
            width: 100%;
            height: 100%;
            max-height: none;
            display: grid; grid-template-rows: 1fr auto; align-items: stretch;
            position: relative;
            z-index: 1;
        }
        .doorpi-user-main { min-height: 0; display: flex; flex-direction: column; align-items: center; justify-content: center; }
        .doorpi-user-footer { display: flex; flex-direction: column; align-items: center; gap: clamp(12px, 1.6vh, 20px); padding-bottom: clamp(4px, .8vh, 14px); }
        .doorpi-user-clock { position: absolute; top: clamp(2px, .7vh, 12px); right: clamp(2px, .7vw, 14px); color: rgba(255,255,255,.96); font-size: clamp(1.15rem, 1.55vw, 2rem); font-weight: 400; font-variant-numeric: tabular-nums; letter-spacing: .02em; }
        .doorpi-manager-panel {
            width: min(980px, 94vw); max-height: 86vh;
            display: flex; flex-direction: column; gap: 22px;
            background: rgba(16, 16, 28, 0.6);
            padding: clamp(24px, 3vw, 40px);
            border-radius: clamp(16px, 2vw, 24px);
            border: 1px solid rgba(255,255,255,0.1);
            box-shadow: 0 24px 64px rgba(0,0,0,0.5);
        }

        .doorpi-panel-head { width: 100%; display: flex; justify-content: space-between; gap: 18px; align-items: flex-start; }
        .doorpi-user-panel .doorpi-panel-head { flex: 0 0 auto; flex-direction: column; align-items: center; text-align: center; justify-content: center; padding-top: 0; }
    
        .doorpi-panel-title {
            font-size: clamp(2.2rem, 3.2vw, 4.4rem);
            font-weight: 200;
            letter-spacing: -0.03em;
            color: #ffffff;
            margin: 0;
            line-height: 1.05;
            text-shadow: 0 2px 40px rgba(80,100,255,0.25);
        }
        .doorpi-panel-sub {
            font-size: clamp(0.95rem, 1.1vw, 1.4rem);
            color: rgba(255,255,255,0.55);
            margin: clamp(5px, .7vh, 9px) 0 0;
            line-height: 1.6;
            font-weight: 300;
        }

        /* MANAGER STYLES */
        .doorpi-manager-panel .doorpi-panel-title { font-size: clamp(2rem, 3vw, 3rem); text-align: left; }
        .doorpi-manager-panel .doorpi-panel-sub { text-align: left; }
        .doorpi-manager-row { background: rgba(255,255,255,.075); border: 1px solid rgba(255,255,255,.13); border-radius: 12px; color: #fff; padding: 14px 16px; display: flex; align-items: center; justify-content: space-between; gap: 14px; }
        .doorpi-manager-form { display: grid; grid-template-columns: 1fr auto auto auto; gap: 10px; }
        .doorpi-manager-input, .doorpi-choice-trigger { background: rgba(255,255,255,.06); border: 1px solid rgba(255,255,255,.16); border-radius: 12px; color: #fff; font: inherit; padding: 13px 16px; outline: none; box-sizing: border-box; transition: all 0.2s; }
        .doorpi-manager-input:focus, .doorpi-choice-trigger:focus, .doorpi-manager-btn:focus, .doorpi-manager-btn:hover { border-color: #fff; box-shadow: 0 0 0 4px rgba(255,255,255,1); background: rgba(255,255,255,0.1); }
        .doorpi-choice-wrap { position: relative; }
        .doorpi-choice-trigger { width: 100%; min-height: 50px; display: flex; align-items: center; justify-content: space-between; gap: 12px; text-align: left; cursor: pointer; }
        .doorpi-choice-trigger::after { content: 'v'; font-size: .8rem; color: rgba(255,255,255,.58); }
        .doorpi-choice-wrap.is-disabled { opacity: .48; pointer-events: none; }
        .doorpi-choice-wrap.is-open .doorpi-choice-trigger, .doorpi-choice-option:focus { border-color: #fff; box-shadow: 0 0 0 4px rgba(255,255,255,.15); }
        .doorpi-choice-menu { display: none; position: absolute; z-index: 4; left: 0; right: 0; top: calc(100% + 6px); background: #1a1a2e; border: 1px solid rgba(255,255,255,.18); border-radius: 12px; padding: 6px; box-shadow: 0 18px 40px rgba(0,0,0,.42); }
        .doorpi-choice-wrap.is-open .doorpi-choice-menu { display: flex; flex-direction: column; gap: 4px; }
        .doorpi-choice-option { background: transparent; border: 1px solid transparent; border-radius: 8px; color: #fff; font: inherit; text-align: left; padding: 11px 12px; cursor: pointer; outline: none; transition: background 0.15s; }
        .doorpi-choice-option:hover, .doorpi-choice-option.is-selected { background: rgba(255,255,255,.11); }
        .doorpi-share-select { display: none; }

        .doorpi-manager-btn { background: rgba(255,255,255,.10); border: 1px solid rgba(255,255,255,.16); border-radius: 12px; color: #fff; font: inherit; font-weight: 600; padding: 12px 20px; cursor: pointer; outline: none; transition: all 0.2s; }
        .doorpi-manager-btn.primary { background: #fff; color: #07071a; border-color: transparent; transition: background 0.1s, color 0.1s; }
        .doorpi-manager-btn.primary:hover { background: #e8e8e8; color: #07071a; border-color: transparent; box-shadow: none; }
        .doorpi-manager-btn.primary:focus { background: #fff; outline: 3px solid #fff; outline-offset: 3px; box-shadow: none; transition: none !important; }
        .doorpi-manager-list { display: flex; flex-direction: column; gap: 10px; overflow: auto; padding-right: 4px; }

        .doorpi-status { min-height: 20px; color: rgba(255,255,255,.62); }
        .doorpi-status.error { color: rgba(255,110,110,.95); }
        .doorpi-status.success { color: rgba(110,230,150,.95); }
        .doorpi-share-grid { display: grid; grid-template-columns: 1fr 1fr; gap: 10px; margin-top: 14px; }
        .doorpi-shared-note { font-size: .85rem; color: rgba(120,190,255,.9); margin-top: 8px; }
        .doorpi-pin-panel { position: fixed; inset: 0; z-index: 10002; display: flex; align-items: center; justify-content: center; padding: clamp(40px, 6vh, 76px) clamp(24px, 5vw, 64px) clamp(260px, 34vh, 380px); box-sizing: border-box; background: rgba(5,6,12,.72); backdrop-filter: blur(34px) saturate(1.35); -webkit-backdrop-filter: blur(34px) saturate(1.35); }
        .doorpi-pin-box { width: min(520px, 92vw); display: flex; flex-direction: column; align-items: center; gap: clamp(14px, 1.8vh, 24px); color: #fff; text-align: center; animation: doorpiCardRise .26s cubic-bezier(.16,1,.3,1) backwards; }
        .doorpi-pin-identity { display: flex; flex-direction: column; align-items: center; gap: 14px; }
        .doorpi-pin-avatar { width: clamp(92px, 8vw, 128px); height: clamp(92px, 8vw, 128px); border-radius: 50%; overflow: hidden; display: flex; align-items: center; justify-content: center; background: rgba(255,255,255,.075); border: 2px solid rgba(255,255,255,.18); color: rgba(255,255,255,.72); font-size: clamp(28px, 3vw, 44px); box-shadow: 0 18px 46px rgba(0,0,0,.34); }
        .doorpi-pin-avatar img { width: 100%; height: 100%; object-fit: cover; }
        .doorpi-pin-title { margin: 0; color: #fff; font-size: clamp(1.55rem, 2.2vw, 2.7rem); font-weight: 520; letter-spacing: 0; }
        .doorpi-pin-sub { margin: -8px 0 0; color: rgba(255,255,255,.48); font-size: clamp(.92rem, 1vw, 1.15rem); line-height: 1.35; }
        .doorpi-pin-dots { display: flex; justify-content: center; gap: clamp(16px, 2vw, 28px); margin: clamp(2px, 1vh, 12px) 0 0; min-height: clamp(48px, 4.8vw, 70px); padding: 8px 18px; border: 0; background: transparent; outline: none; }
        .doorpi-pin-dot { width: clamp(17px, 1.55vw, 27px); height: clamp(17px, 1.55vw, 27px); border-radius: 50%; border: 2px solid rgba(255,255,255,.45); background: transparent; box-shadow: 0 0 0 0 rgba(255,255,255,0); transition: background .12s, border-color .12s, transform .12s, box-shadow .12s; }
        .doorpi-pin-dot.filled { background: #fff; border-color: #fff; transform: scale(1.06); box-shadow: 0 0 24px rgba(255,255,255,.28); }
        .doorpi-pin-dots:focus .doorpi-pin-dot.focused, .doorpi-pin-dots.nav-focused-el .doorpi-pin-dot.focused { border-color: #fff; box-shadow: 0 0 0 6px rgba(255,255,255,.14), 0 0 22px rgba(255,255,255,.22); transform: scale(1.14); }
        .doorpi-pin-panel.pin-error .doorpi-pin-dot.error { animation: doorpiPinShake .28s cubic-bezier(.36,.07,.19,.97); background: rgba(255,95,95,.95); border-color: rgba(255,135,135,.98); box-shadow: 0 0 24px rgba(255,75,75,.36); }
        @keyframes doorpiPinShake { 0%,100% { transform: translateX(0); } 20% { transform: translateX(-10px); } 40% { transform: translateX(8px); } 60% { transform: translateX(-5px); } 80% { transform: translateX(4px); } }
        .doorpi-pin-input { position: absolute; width: 1px; height: 1px; opacity: 0; pointer-events: none; }
        .doorpi-pin-recovery-input { width: min(420px, 82vw); min-height: 52px; padding: 0 16px; border: 1px solid rgba(255,255,255,.16); border-radius: 12px; background: rgba(255,255,255,.07); color: #fff; font: inherit; text-align: center; outline: none; box-sizing: border-box; }
        .doorpi-pin-recovery-input:focus { border-color: #fff; box-shadow: 0 0 0 4px rgba(255,255,255,.14); background: rgba(255,255,255,.11); }
        .doorpi-pin-recovery-link { margin-top: -8px; border: 0; background: transparent; color: rgba(255,255,255,.54); font: inherit; font-size: clamp(.86rem, .92vw, 1rem); cursor: pointer; outline: none; text-decoration: none; }
        .doorpi-pin-recovery-link:focus, .doorpi-pin-recovery-link:hover { color: #fff; text-decoration: underline; text-underline-offset: 4px; }
        .doorpi-pin-recovery-link[hidden], .doorpi-pin-recovery-input[hidden], .doorpi-pin-dots[hidden] { display: none; }
        .doorpi-pin-error { min-height: 22px; color: rgba(255,120,120,.95); font-size: clamp(.9rem, .95vw, 1.05rem); }
        .doorpi-pin-actions { display: flex; gap: 12px; justify-content: center; margin-top: 2px; }
        .doorpi-pin-actions .doorpi-manager-btn { min-width: 104px; min-height: 42px; border-radius: 999px; background: rgba(255,255,255,.06); border-color: rgba(255,255,255,.14); color: rgba(255,255,255,.72); padding: 10px 18px; }
        .doorpi-pin-actions .doorpi-manager-btn.primary { background: rgba(255,255,255,.92); color: #080812; }
        .doorpi-pin-actions .doorpi-manager-btn:focus, .doorpi-pin-actions .doorpi-manager-btn:hover { border-color: #fff; box-shadow: 0 0 0 3px rgba(255,255,255,.18); color: #fff; }
        .doorpi-pin-actions .doorpi-manager-btn.primary:focus, .doorpi-pin-actions .doorpi-manager-btn.primary:hover { color: #080812; box-shadow: 0 0 0 3px rgba(255,255,255,.22), 0 12px 30px rgba(0,0,0,.28); }

/* USER CARDS STYLES */
    .doorpi-user-picker-layout {
        --doorpi-user-gap: clamp(24px, 3vw, 48px);
        --doorpi-user-edge-margin: clamp(72px, 7vw, 280px);
        --doorpi-user-carousel-width: calc(100vw - (var(--doorpi-user-edge-margin) * 2));
        flex: 0 1 auto;
        min-height: auto;
        display: flex;
        justify-content: center;
        align-items: center;
        margin-top: clamp(18px, 2.4vh, 34px);
        width: 100%;
        max-width: 100vw;
    }

    .doorpi-user-scroll-area {
        width: var(--doorpi-user-carousel-width);
        min-width: 0;
        overflow-x: auto;
        overflow-y: hidden;
        scroll-behavior: auto;

        /* Reserva vertical para o leve aumento do item focado sem alterar o centro. */
        padding: 22px 15px;
        box-sizing: border-box;

        scroll-snap-type: x proximity;
        scroll-padding-inline: 50%;

        scrollbar-width: none;
        -ms-overflow-style: none;
    }
    .doorpi-user-scroll-area::-webkit-scrollbar { display: none; }

    .doorpi-user-track {
        display: flex;
        align-items: center;
        gap: var(--doorpi-user-gap);
        width: max-content;
    }

    .doorpi-user-snap-spacer {
        flex: 0 0 max(
            0px,
            calc((var(--doorpi-user-carousel-width) / 2) - (var(--doorpi-user-avatar-size) / 2) - var(--doorpi-user-gap) - 15px)
        );
        height: 1px;
    }

    /* Fantasma sutil para garantir que o último elemento trave corretamente sem bater na parede */
    .doorpi-user-track::after {
        content: '';
        display: block;
        padding-right: 1px;
    }

    .doorpi-user-card {
        background: none;
        border: none;
        color: #fff;
        display: flex;
        flex-direction: column;
        align-items: center;
        gap: clamp(18px, 1.9vw, 24px);
        cursor: pointer;
        outline: none;
        padding: 0;
        opacity: var(--doorpi-card-opacity, 1);
        transition: transform .2s cubic-bezier(0.22, 1, 0.36, 1), opacity .18s ease;
        position: relative;
        animation: doorpiOverlayFadeIn var(--doorpi-shell-motion-feedback) ease-out backwards;
        flex-shrink: 0;

        /* Força a lista a sempre parar alinhada no início deste card */
        scroll-snap-align: center;
    }

    @keyframes doorpiCardRise {
        from { opacity: 0; translate: 0 24px; }
        to { opacity: 1; translate: 0 0; }
    }

    .doorpi-user-card:focus,
    .doorpi-user-card:hover {
        opacity: 1;
        transform: translateY(-8px) scale(1.06);
    }

    .doorpi-user-panel .doorpi-avatar {
        width: var(--doorpi-user-avatar-size);
        height: var(--doorpi-user-avatar-size);
        border-radius: 50%;
        background:var(--doorpi-profile-avatar-fill, linear-gradient(145deg, #536b96, #252c49));
        border:clamp(2px, .16vw, 6px) solid var(--doorpi-shell-edge);
        box-sizing: border-box;
        display: flex;
        align-items: center;
        justify-content: center;
        overflow: hidden;
        color:var(--doorpi-shell-ink);
        font-size: clamp(38px, 5vw, 58px);
        box-shadow:inset 0 1px 0 #d1f7ff45, 0 14px 36px #020b1938;
        transition:border-color .2s, box-shadow .2s;
        position: relative;
        z-index: 2;
    }
    .doorpi-avatar img{
        width: 100%;
        height: 100%;
        object-fit: cover;
    }
    .doorpi-user-panel .doorpi-avatar > svg { width:44%; height:44%; stroke-width:1.6; }
    .doorpi-user-card:nth-of-type(3n+1) { --doorpi-profile-avatar-fill:linear-gradient(145deg, #9c795d, #49344d); }
    .doorpi-user-card:nth-of-type(3n+2) { --doorpi-profile-avatar-fill:linear-gradient(145deg, #477e92, #2b3759); }
    .doorpi-user-card:nth-of-type(3n) { --doorpi-profile-avatar-fill:linear-gradient(145deg, #826aa4, #383356); }

    .doorpi-user-card:focus .doorpi-avatar,
    .doorpi-user-card:hover .doorpi-avatar {
        border-color:var(--doorpi-shell-focus);
        box-shadow:0 0 0 4px #0b1232, 0 0 0 6px var(--doorpi-shell-focus), 0 14px 34px #8f82d322;
    }

    .doorpi-user-name {
        font-size: clamp(.92rem, 1.08vw, 1.22rem);
        font-weight: 500;
        text-align: center;
        letter-spacing: 0.02em;
        color:var(--doorpi-shell-ink);
        transition: color 0.2s;
        z-index: 2;
    }

    .doorpi-user-card:focus .doorpi-user-name,
    .doorpi-user-card:hover .doorpi-user-name {
        color: #fff;
    }

    .doorpi-user-card.is-current .doorpi-user-name::after {
        content: '';
        display: block;
        width: 24px;
        height: 2px;
        margin: 9px auto 0;
        border-radius: 999px;
        background: rgba(255,255,255,0.78);
        box-shadow: 0 0 12px rgba(255,255,255,0.32);
    }

    .doorpi-create-user-icon {
        font-size:0;
        position:relative;
        width:clamp(26px, 2.2vw, 72px);
        height:clamp(26px, 2.2vw, 72px);
        font-weight: 200;
        color:var(--doorpi-shell-accent);
        transition: color var(--doorpi-shell-motion-feedback), transform var(--doorpi-shell-motion-feedback) ease-out;
        line-height: 1;
    }
    .doorpi-create-user-icon::before, .doorpi-create-user-icon::after {
        content:''; position:absolute; top:50%; left:50%;
        width:100%; height:3px; background:currentColor;
        transform:translate(-50%, -50%);
    }
    .doorpi-create-user-icon::after { transform:translate(-50%, -50%) rotate(90deg); }

    .doorpi-user-card.create-card .doorpi-avatar {
        border-style: solid;
        border-color: rgb(255 255 255 / 0%);
        background: rgb(255 255 255 / 9%);
    }

    .doorpi-user-card.create-card:focus .doorpi-avatar,
    .doorpi-user-card.create-card:hover .doorpi-avatar {
        border-color: rgba(255,255,255,0.6);
    }

    .doorpi-user-card.create-card:focus .doorpi-create-user-icon,
    .doorpi-user-card.create-card:hover .doorpi-create-user-icon {
        color: #fff;
        transform: rotate(90deg) scale(1.1);
    }

    /* Seletor de perfil: cabeçalho editorial e mais identidades visíveis por linha. */
    .doorpi-user-panel {
        --doorpi-user-avatar-size: max(148px, calc(220 * var(--doorpi-shell-unit)));
    }

    .doorpi-user-main {
        align-items: center;
        justify-content: center;
        gap:calc(30 * var(--doorpi-shell-unit));
        padding-inline: clamp(28px, 5vw, 96px);
        box-sizing: border-box;
    }

    .doorpi-user-panel .doorpi-panel-head {
        width: 100%;
        margin-inline: auto;
        align-items: flex-start;
        justify-content: center;
        text-align: left;
        padding-left:3vw;
        margin-bottom:clamp(12px, 2vh, 40px);
    }

    .doorpi-user-panel .doorpi-panel-title {
        max-width:15ch;
        font-size:clamp(30px, 3vw, 88px);
        font-weight:350;
        letter-spacing:-.025em;
        text-shadow:none;
    }

    .doorpi-user-panel .doorpi-panel-sub {
        font-size:clamp(16px, 1.1vw, 30px);
        color:var(--doorpi-shell-muted);
        font-weight:400;
    }

    .doorpi-user-picker-layout {
        --doorpi-user-gap:calc(32 * var(--doorpi-shell-unit));
        --doorpi-user-edge-margin: clamp(72px, 7vw, 280px);
        margin-top: 0;
    }

    .doorpi-user-scroll-area {
        padding-block:clamp(20px, 2vh, 44px) clamp(26px, 3vh, 66px);
    }

    .doorpi-user-card {
        gap: clamp(18px, 1.9vw, 24px);
        opacity: var(--doorpi-card-opacity, 1);
    }

    .doorpi-user-card:focus,
    .doorpi-user-card:hover {
        transform: translateY(-5px) scale(1.04);
    }

    .doorpi-user-name {
        font-size:max(19px, calc(23 * var(--doorpi-shell-unit)));
        line-height:1.25;
    }

    .doorpi-user-card.create-card .doorpi-avatar {
        transform: scale(.72);
        background:var(--doorpi-shell-surface);
        border-color:var(--doorpi-shell-edge);
        transition: transform .2s cubic-bezier(.22,1,.36,1), border-color .2s, background .2s;
    }

    .doorpi-user-card.create-card:focus .doorpi-avatar,
    .doorpi-user-card.create-card:hover .doorpi-avatar {
        transform: scale(.8);
        background:var(--doorpi-shell-focus-fill);
    }

    .doorpi-user-footer {
        position: relative;
        width: 100%;
        max-width: none;
        margin-inline: auto;
        padding: 0 clamp(28px, 5vw, 96px) clamp(12px, 2vh, 28px);
        box-sizing: border-box;
        flex-direction: row;
        justify-content: center;
        align-items: center;
    }

    .doorpi-user-footer #doorpiCloseUsers {
        position: absolute;
        left: clamp(28px, 5vw, 96px);
        bottom: clamp(12px, 2vh, 28px);
        font-size:max(16px, calc(17 * var(--doorpi-shell-unit)));
        color:var(--doorpi-shell-ink);
        background:var(--doorpi-shell-surface);
        border-color:var(--doorpi-shell-edge);
    }

    .doorpi-user-footer .doorpi-power-row {
        margin: 0;
    }

    @media (max-height:800px) {
        .doorpi-user-panel .doorpi-panel-title { font-size:34px; }
    }
    @media (prefers-reduced-motion: reduce) {
        .doorpi-user-overlay, .doorpi-user-card, .doorpi-user-card .doorpi-avatar,
        .doorpi-user-card .doorpi-user-name, .doorpi-user-footer button {
            animation:none !important; transition:none !important;
        }
    }



        @media(max-width: 760px) {
            .doorpi-manager-form, .doorpi-share-grid { grid-template-columns: 1fr; }
            .doorpi-user-overlay, .doorpi-manager-overlay { padding: 24px; }
            .doorpi-user-panel .doorpi-panel-title { font-size: 2.5rem; }
            .doorpi-user-main { padding-inline: 18px; }
            .doorpi-user-panel .doorpi-panel-head { align-items: center; text-align: center; }
            .doorpi-user-footer { padding-inline: 18px; flex-direction: column; justify-content: center; }
            .doorpi-user-footer #doorpiCloseUsers { position: static; }
        }
`;
        document.head.appendChild(s);

        const isVisible = (el) => !!(el && el.style.display !== 'none' && el.offsetWidth > 0 && el.offsetHeight > 0);
        window.isDoorpiQuickMenuBlocked = function () {
            const body = document.body;
            const quickPanel = document.getElementById('doorpiQuickPanel');
            const quickPanelOpen = quickPanel?.classList.contains('visible') && isVisible(quickPanel);
            if (quickPanelOpen) return false;

            if (window.isDoorpiSessionTransitionActive?.() || window.DoorpiIntro?.isRunning?.()) return true;
            if (window.isNavMenuOpen || body.classList.contains('nav-menu-active')) return true;
            if (window.isModalOpen || window.isSetupOpen || window._vkbIsOpen || window.isGlobalLoading) return true;
            if (typeof isCtxMenuOpen !== 'undefined' && isCtxMenuOpen) return true;
            if (typeof isEditModalOpen !== 'undefined' && isEditModalOpen) return true;
            if (window.isStoreSessionMenuOpen?.() || window.isGameFocusFallbackPopupOpen?.()) return true;

            const blockingSelectors = [
                '#addGameContainer',
                '#sessionConflictOverlay.visible',
                '#gameFocusFallbackOverlay.visible',
                '#doorpiUserSwitchLogout.visible',
                '#gameLaunchOverlay.visible',
                '#gameLaunchOverlay.execution-lock-visible',
                '.doorpi-update-prompt.is-visible',
                '.doorpi-pin-panel',
                '.edit-modal-overlay',
                '#globalLoadingOverlay'
            ];
            if (blockingSelectors.some(selector => Array.from(document.querySelectorAll(selector)).some(isVisible))) return true;

            return Array.from(document.querySelectorAll('.doorpi-user-overlay, .doorpi-manager-overlay'))
                .some(el => el.id !== 'doorpiQuickPanel' && isVisible(el));
        };

        let quickMenuVisibilityRaf = 0;
        window.updateDoorpiQuickMenuAvailability = function () {
            if (quickMenuVisibilityRaf) return;
            quickMenuVisibilityRaf = requestAnimationFrame(() => {
                quickMenuVisibilityRaf = 0;
                document.body.classList.toggle('quick-menu-unavailable', !!window.isDoorpiQuickMenuBlocked?.());
            });
        };
        new MutationObserver(() => window.updateDoorpiQuickMenuAvailability?.())
            .observe(document.body, { childList: true, subtree: true, attributes: true, attributeFilter: ['class', 'style'] });
        document.addEventListener('focusin', () => window.updateDoorpiQuickMenuAvailability?.());
        window.updateDoorpiQuickMenuAvailability();
    }

    function renderDoorpiChoice(id, options, value, disabled = false) {
        const safeOptions = Array.isArray(options) && options.length
            ? options
            : [{ value: '', label: t('noOptionsAvailable') }];
        const selected = safeOptions.find(opt => String(opt.value) === String(value)) || safeOptions[0];
        return `
            <div class="doorpi-choice-wrap${disabled ? ' is-disabled' : ''}" id="${escapeHtml(id)}" data-value="${escapeHtml(selected.value)}" data-disabled="${disabled ? 'true' : 'false'}">
                <button class="doorpi-choice-trigger" type="button" tabindex="0" aria-haspopup="listbox" aria-expanded="false">
                    <span>${escapeHtml(selected.label)}</span>
                </button>
                <div class="doorpi-choice-menu" role="listbox">
                    ${safeOptions.map(opt => `
                        <button class="doorpi-choice-option${String(opt.value) === String(selected.value) ? ' is-selected' : ''}" type="button" tabindex="0" data-value="${escapeHtml(opt.value)}" role="option">
                            ${escapeHtml(opt.label)}
                        </button>
                    `).join('')}
                </div>
            </div>
        `;
    }

    function bindDoorpiChoice(root, onChange) {
        if (!root) return;
        const trigger = root.querySelector('.doorpi-choice-trigger');
        const options = Array.from(root.querySelectorAll('.doorpi-choice-option'));
        const setOpen = (open) => {
            if (root.dataset.disabled === 'true') return;
            root.classList.toggle('is-open', open);
            trigger?.setAttribute('aria-expanded', open ? 'true' : 'false');
            if (open) {
                const selected = root.querySelector('.doorpi-choice-option.is-selected') || options[0];
                selected?.focus({ preventScroll: true });
            }
        };
        trigger?.addEventListener('click', () => setOpen(!root.classList.contains('is-open')));
        options.forEach(option => {
            option.addEventListener('click', () => {
                const value = option.dataset.value || '';
                const label = option.textContent.trim();
                root.dataset.value = value;
                trigger.querySelector('span').textContent = label;
                options.forEach(opt => opt.classList.toggle('is-selected', opt === option));
                setOpen(false);
                trigger.focus({ preventScroll: true });
                onChange?.(value);
            });
        });
    }

    function setDoorpiChoiceDisabled(id, disabled) {
        const root = document.getElementById(id);
        if (!root) return;
        root.dataset.disabled = disabled ? 'true' : 'false';
        root.classList.toggle('is-disabled', disabled);
        root.classList.remove('is-open');
        root.querySelector('.doorpi-choice-trigger')?.setAttribute('aria-expanded', 'false');
    }

    function getDoorpiChoiceValue(id) {
        return document.getElementById(id)?.dataset.value || '';
    }

    function avatarMarkup(user) {
        const image = window._doorpiProfilePhotoMarkup?.(user) ||
            (user.PhotoBase64 ? `<img src="${_normalizeUserPhotoSrc(user.PhotoBase64)}" />` : '');
        return `<div class="doorpi-avatar">${image || `<svg viewBox="0 0 24 24" width="40" height="40" stroke="currentColor" fill="none" stroke-width="2"><circle cx="12" cy="8" r="4"/><path d="M4 20c0-4 3.6-7 8-7s8 3 8 7"/></svg>`}</div>`;
    }

    function closeUserPinPrompt(options = {}) {
        window._vkbForceClose?.({
            restoreFocus: options.restoreFocus !== false,
            immediate: options.immediate === true
        });
        const prompt = document.getElementById('doorpiUserPinPrompt');
        prompt?._doorpiCleanup?.();
        prompt?.remove();
    }

    function updateUserPinDots(prompt, value, markError = false) {
        const len = String(value || '').length;
        const focusIdx = Math.min(3, len);
        prompt?.querySelectorAll('.doorpi-pin-dot').forEach((dot, idx) => {
            dot.classList.toggle('filled', idx < len);
            dot.classList.toggle('focused', idx === focusIdx);
            dot.classList.toggle('error', !!markError && idx < Math.max(1, len));
        });
    }

    function setUserPinError(message, countAttempt = false) {
        const prompt = document.getElementById('doorpiUserPinPrompt');
        if (!prompt) return false;
        prompt.dataset.submitting = 'false';
        prompt.classList.remove('pin-error');
        void prompt.offsetWidth;
        prompt.classList.add('pin-error');
        window._pendingUserSwitchId = '';
        let shouldRevealRecovery = false;
        if (countAttempt) {
            const attempts = Number(prompt.dataset.failedAttempts || '0') + 1;
            prompt.dataset.failedAttempts = String(attempts);
            const recoveryBtn = prompt.querySelector('#doorpiUserPinRecovery');
            if (recoveryBtn && attempts >= 3) recoveryBtn.hidden = false;
            shouldRevealRecovery = attempts === 3 && !!recoveryBtn;
        }
        const error = prompt.querySelector('#doorpiUserPinError');
        const input = prompt.querySelector('#doorpiUserPinInput');
        if (error) error.textContent = message || '';
        if (input) {
            const failedPin = String(input.value || '').replace(/\D/g, '').slice(0, 4);
            updateUserPinDots(prompt, failedPin, true);
            input.value = '';
            if (shouldRevealRecovery) {
                window._vkbForceClose?.();
                setTimeout(() => prompt.querySelector('#doorpiUserPinRecovery')?.focus(), 380);
            } else {
                setTimeout(() => {
                    input.focus();
                    window._vkbOpen?.(input, input._doorpiPinCallbacks || { mode: 'numeric' });
                }, window._vkbIsOpen ? 0 : 380);
            }
        }
        setTimeout(() => {
            prompt.classList.remove('pin-error');
            updateUserPinDots(prompt, '');
        }, 360);
        return true;
    }

    function setUserPinRecoveryError(message) {
        const prompt = document.getElementById('doorpiUserPinPrompt');
        if (!prompt) return false;
        prompt.dataset.submitting = 'false';
        window._pendingUserSwitchId = '';
        const error = prompt.querySelector('#doorpiUserPinError');
        if (error) error.textContent = message || t('pinRecoveryFailed');
        const focused = prompt.querySelector('.doorpi-pin-recovery-input:not([hidden]), #doorpiUserPinDots:not([hidden])');
        setTimeout(() => focused?.focus?.(), 80);
        return true;
    }

    function showUserPinPrompt(user) {
        closeUserPinPrompt();
        const prompt = document.createElement('div');
        prompt.id = 'doorpiUserPinPrompt';
        prompt.className = 'doorpi-pin-panel';
        prompt.dataset.profileId = String(user.Id || user.id || '');
        prompt.dataset.mode = 'pin';
        prompt.dataset.failedAttempts = '0';
        const fallbackPinAvatar = `
            <svg viewBox="0 0 24 24" fill="none" aria-hidden="true">
                <circle cx="12" cy="8.2" r="3.6" stroke="currentColor" stroke-width="1.8"/>
                <path d="M5.8 19.2c1-3.2 3.2-5 6.2-5s5.2 1.8 6.2 5" stroke="currentColor" stroke-width="1.8" stroke-linecap="round"/>
            </svg>`;
        const pinAvatar = user.PhotoBase64 || user.PhotoSourceUrl
            ? (window._doorpiProfilePhotoMarkup?.(user) || `<img src="${_normalizeUserPhotoSrc(user.PhotoBase64)}" />`)
            : fallbackPinAvatar;
        prompt.innerHTML = `
            <div class="doorpi-pin-box">
                <div class="doorpi-pin-identity">
                    <div class="doorpi-pin-avatar">${pinAvatar}</div>
                    <h3 class="doorpi-pin-title">${escapeHtml(user.Name || '')}</h3>
                    <p class="doorpi-pin-sub">${t('pinPromptTitle')}</p>
                </div>
                <button class="doorpi-pin-dots" id="doorpiUserPinDots" type="button" tabindex="0" aria-label="${escapeHtml(t('pinPromptTitle'))}">
                    <span class="doorpi-pin-dot"></span>
                    <span class="doorpi-pin-dot"></span>
                    <span class="doorpi-pin-dot"></span>
                    <span class="doorpi-pin-dot"></span>
                </button>
                <input class="doorpi-pin-input" id="doorpiUserPinInput" type="password" inputmode="numeric" pattern="[0-9]*" maxlength="4" readonly tabindex="0" />
                <input class="doorpi-pin-recovery-input" id="doorpiPinRecoveryNameInput" type="text" readonly tabindex="0" hidden />
                <button class="doorpi-pin-recovery-link" id="doorpiUserPinRecovery" tabindex="0" hidden>${t('pinRecoveryForgot')}</button>
                <div class="doorpi-pin-error" id="doorpiUserPinError"></div>
                <div class="doorpi-pin-actions">
                    <button class="doorpi-manager-btn" id="doorpiUserPinCancel" tabindex="0">${t('vkbCancel')}</button>
                    <button class="doorpi-manager-btn primary" id="doorpiUserPinOk" tabindex="0">${t('vkbOk')}</button>
                </div>
            </div>`;
        document.body.appendChild(prompt);

        const input = prompt.querySelector('#doorpiUserPinInput');
        const dotsBtn = prompt.querySelector('#doorpiUserPinDots');
        const recoveryInput = prompt.querySelector('#doorpiPinRecoveryNameInput');
        const recoveryBtn = prompt.querySelector('#doorpiUserPinRecovery');
        const subtitle = prompt.querySelector('.doorpi-pin-sub');
        const errorEl = prompt.querySelector('#doorpiUserPinError');
        const actions = prompt.querySelector('.doorpi-pin-actions');
        const placeRecoveryHelpAboveInput = () => {
            if (errorEl && recoveryInput?.parentNode) recoveryInput.parentNode.insertBefore(errorEl, recoveryInput);
        };
        const placeRecoveryHelpDefault = () => {
            if (errorEl && actions?.parentNode) actions.parentNode.insertBefore(errorEl, actions);
        };
        let recoveryUserName = '';

        const pinDigits = () => String(input.value || '').replace(/\D/g, '').slice(0, 4);
        const setError = (message) => {
            if (errorEl) errorEl.textContent = message || '';
        };
        const bindActions = (secondaryText, secondaryAction, primaryText, primaryAction) => {
            actions.innerHTML = `
                <button class="doorpi-manager-btn" id="doorpiPinSecondary" tabindex="0">${secondaryText}</button>
                <button class="doorpi-manager-btn primary" id="doorpiPinPrimary" tabindex="0">${primaryText}</button>
            `;
            actions.querySelector('#doorpiPinSecondary')?.addEventListener('click', secondaryAction);
            actions.querySelector('#doorpiPinPrimary')?.addEventListener('click', primaryAction);
        };
        const submit = () => {
            if (prompt.dataset.mode !== 'pin') return;
            if (prompt.dataset.submitting === 'true') return;
            const pin = pinDigits();
            if (pin.length < 4) {
                setUserPinError(t('pinPromptEmpty'));
                return;
            }
            prompt.dataset.submitting = 'true';
            window._pendingUserSwitchId = user.Id;
            input._doorpiVkbReturnFocus = null;
            window._vkbForceClose?.();
            postToHost({ action: 'selectUser', userId: user.Id, pin });
        };
        const cancel = () => {
            closeUserPinPrompt();
            Array.from(document.querySelectorAll('.doorpi-user-card[data-user-id]'))
                .find(card => String(card.dataset.userId) === String(user.Id))
                ?.focus();
        };

        const showPinEntry = () => {
            prompt.dataset.mode = 'pin';
            prompt.dataset.submitting = 'false';
            placeRecoveryHelpDefault();
            subtitle.textContent = t('pinPromptTitle');
            setError('');
            input.value = '';
            recoveryInput.hidden = true;
            recoveryInput.value = '';
            dotsBtn.hidden = false;
            recoveryBtn.hidden = Number(prompt.dataset.failedAttempts || '0') < 3;
            bindActions(t('vkbCancel'), cancel, t('vkbOk'), submit);
            updateUserPinDots(prompt, '');
            dotsBtn.focus();
        };

        const showRecoveryNewPin = () => {
            prompt.dataset.mode = 'recoveryPin';
            prompt.dataset.submitting = 'false';
            placeRecoveryHelpDefault();
            subtitle.textContent = t('pinRecoveryNewPinTitle');
            setError(t('pinRecoveryNewPinHint'));
            input.value = '';
            recoveryInput.hidden = true;
            dotsBtn.hidden = false;
            recoveryBtn.hidden = true;
            bindActions(t('vkbCancel'), cancel, t('pinRecoverySave'), submitRecoveryPin);
            updateUserPinDots(prompt, '');
            setTimeout(() => openPinKeyboard(), 80);
        };

        const submitRecoveryName = () => {
            const typedName = recoveryInput.value || '';
            if (typedName !== (user.Name || '')) {
                setError(t('pinRecoveryNameMismatch'));
                recoveryInput.focus();
                return;
            }
            recoveryUserName = typedName;
            window._vkbForceClose?.();
            showRecoveryNewPin();
        };

        const showRecoveryName = () => {
            prompt.dataset.mode = 'recoveryName';
            prompt.dataset.submitting = 'false';
            placeRecoveryHelpAboveInput();
            subtitle.textContent = t('pinRecoveryNameTitle');
            setError(t('pinRecoveryNameHint'));
            input.value = '';
            recoveryInput.value = '';
            recoveryInput.placeholder = t('pinRecoveryNamePlaceholder');
            recoveryInput.hidden = false;
            recoveryBtn.hidden = true;
            dotsBtn.hidden = true;
            bindActions(t('vkbCancel'), cancel, t('vkbOk'), submitRecoveryName);
            recoveryInput._doorpiVkbReturnFocus = null;
            recoveryInput._doorpiRecoveryCallbacks = {
                placement: 'below',
                keepOpenOnEnter: true,
                onEnter: submitRecoveryName,
                onOk: submitRecoveryName,
                onCancel: cancel
            };
            recoveryInput._doorpiVkbCallbacks = recoveryInput._doorpiRecoveryCallbacks;
            setTimeout(() => {
                recoveryInput.removeAttribute('readonly');
                recoveryInput.focus();
                window._vkbOpen?.(recoveryInput, recoveryInput._doorpiRecoveryCallbacks);
            }, 80);
        };

        function submitRecoveryPin() {
            if (prompt.dataset.mode !== 'recoveryPin') return;
            if (prompt.dataset.submitting === 'true') return;
            const pin = pinDigits();
            if (pin.length < 4) {
                setError(t('pinRecoveryPinTooShort'));
                setTimeout(() => openPinKeyboard(), 120);
                return;
            }
            prompt.dataset.submitting = 'true';
            window._pendingUserSwitchId = user.Id;
            window._vkbForceClose?.();
            postToHost({ action: 'recoverUserPin', userId: user.Id, userName: recoveryUserName, pin });
        }

        const showRecoveryConfirm = () => {
            prompt.dataset.mode = 'recoveryConfirm';
            prompt.dataset.submitting = 'false';
            placeRecoveryHelpDefault();
            window._vkbForceClose?.();
            subtitle.textContent = t('pinRecoveryConfirmTitle');
            setError(t('pinRecoveryConfirmBody'));
            input.value = '';
            recoveryInput.hidden = true;
            recoveryBtn.hidden = true;
            dotsBtn.hidden = true;
            bindActions(t('vkbCancel'), showPinEntry, t('pinRecoveryConfirmYes'), showRecoveryName);
            actions.querySelector('#doorpiPinPrimary')?.focus();
        };

        input._doorpiPinCallbacks = {
            mode: 'numeric',
            allowProgrammatic: true,
            onOk: () => prompt.dataset.mode === 'recoveryPin' ? submitRecoveryPin() : submit(),
            onCancel: cancel
        };
        const openPinKeyboard = (event) => {
            if (event && !window._doorpiShouldOpenVkbFromEvent?.(event)) return;
            if (prompt.dataset.submitting === 'true') return;
            if (prompt.dataset.mode !== 'pin' && prompt.dataset.mode !== 'recoveryPin') return;
            input.focus();
            input._doorpiVkbReturnFocus = dotsBtn;
            window._vkbOpen?.(input, input._doorpiPinCallbacks);
        };
        bindActions(t('vkbCancel'), cancel, t('vkbOk'), submit);
        recoveryBtn?.addEventListener('click', showRecoveryConfirm);
        recoveryInput?.addEventListener('click', event => {
            if (event && !window._doorpiShouldOpenVkbFromEvent?.(event)) return;
            if (prompt.dataset.mode !== 'recoveryName') return;
            recoveryInput.removeAttribute('readonly');
            recoveryInput.focus();
            window._vkbOpen?.(recoveryInput, recoveryInput._doorpiRecoveryCallbacks);
        });
        dotsBtn?.addEventListener('click', openPinKeyboard);
        dotsBtn?.addEventListener('keydown', (e) => {
            if (e.key === 'Enter' || e.key === ' ') {
                e.preventDefault();
                openPinKeyboard();
            }
        });
        input.addEventListener('input', () => {
            const digits = String(input.value || '').replace(/\D/g, '').slice(0, 4);
            if (input.value !== digits) input.value = digits;
            updateUserPinDots(prompt, digits);
            if (digits.length === 4) {
                if (prompt.dataset.mode === 'recoveryPin') submitRecoveryPin();
                else submit();
            }
        });
        recoveryInput.addEventListener('input', () => setError(''));
        recoveryInput.addEventListener('keydown', (e) => {
            if (prompt.dataset.mode !== 'recoveryName') return;
            if (e.key === 'Enter') {
                e.preventDefault();
                e.stopPropagation();
                submitRecoveryName();
            }
        });
        const recoveryVkbEnterHandler = (event) => {
            const enterKey = event.target?.closest?.('.vkb-key[data-key="ENTER"]');
            if (!enterKey || !prompt.isConnected || prompt.dataset.mode !== 'recoveryName') return;
            event.preventDefault();
            event.stopPropagation();
            submitRecoveryName();
        };
        document.addEventListener('click', recoveryVkbEnterHandler, true);
        const previousVkbEnterConfirm = window._doorpiVkbShouldConfirmEnter;
        const previousVkbConfirmOverride = window._doorpiVkbConfirmOverride;
        const physicalPinKeyHandler = (event) => {
            if (!prompt.isConnected ||
                (prompt.dataset.mode !== 'pin' && prompt.dataset.mode !== 'recoveryPin') ||
                prompt.dataset.submitting === 'true' ||
                event.ctrlKey || event.altKey || event.metaKey)
                return;

            if (/^[0-9]$/.test(event.key)) {
                event.preventDefault();
                event.stopImmediatePropagation();
                const digits = pinDigits();
                if (digits.length >= 4) return;
                input.value = digits + event.key;
                input.dispatchEvent(new Event('input', { bubbles: true }));
                return;
            }

            if (event.key === 'Backspace' || event.key === 'Delete') {
                event.preventDefault();
                event.stopImmediatePropagation();
                const digits = pinDigits();
                input.value = digits.slice(0, -1);
                input.dispatchEvent(new Event('input', { bubbles: true }));
                return;
            }

            if (event.key === 'Enter') {
                event.preventDefault();
                event.stopImmediatePropagation();
                if (prompt.dataset.mode === 'recoveryPin') submitRecoveryPin();
                else submit();
            }
        };
        document.addEventListener('keydown', physicalPinKeyHandler, true);
        window._doorpiVkbShouldConfirmEnter = () => prompt.isConnected && prompt.dataset.mode === 'recoveryName';
        window._doorpiVkbConfirmOverride = () => {
            if (!prompt.isConnected || prompt.dataset.mode !== 'recoveryName') return false;
            submitRecoveryName();
            return true;
        };
        prompt._doorpiCleanup = () => {
            document.removeEventListener('click', recoveryVkbEnterHandler, true);
            document.removeEventListener('keydown', physicalPinKeyHandler, true);
            window._doorpiVkbShouldConfirmEnter = previousVkbEnterConfirm;
            window._doorpiVkbConfirmOverride = previousVkbConfirmOverride;
        };
        updateUserPinDots(prompt, '');
        prompt.addEventListener('keydown', (e) => {
            if (e.key === 'Escape' || e.key === 'Backspace') {
                e.preventDefault();
                if (prompt.dataset.mode === 'pin') cancel();
                else showPinEntry();
            }
        }, true);

        requestAnimationFrame(() => {
            openPinKeyboard();
        });
    }

let _userPickerThemeWaitVersion=0;
function showUserPicker(users, requireSelection = false) {
    const themeWaitVersion=++_userPickerThemeWaitVersion;
    if(window.DoorpiThemeSelection?.devicePending){
        const profile=String(window._doorpiCurrentUserId||'');
        window.DoorpiThemeSelection.whenDeviceReady().then(()=>{
            if(themeWaitVersion===_userPickerThemeWaitVersion&&profile===String(window._doorpiCurrentUserId||''))showUserPicker(users,requireSelection);
        });
        return;
    }
    if (window.DoorpiIntro?.shouldDeferUserPicker?.()) {
        window.DoorpiIntro.runAfterIntro(() => showUserPicker(users, requireSelection));
        return;
    }

    if (requireSelection) {
        window._doorpiUserSessionReady = false;
        window.setDoorpiSessionLocked?.(true);
    }
    const openedAt = performance.now();
    const blockInheritedActivationUntil = openedAt + 420;
    const blockStrayPointerReleaseUntil = openedAt + 1500;
    let pointerDownAfterOpen = false;
    let suppressNextPointerClick = false;

    ensureDoorpiOverlayStyles();
    let overlay = document.getElementById('doorpiUserPicker');
    // Reopening from Home uses the picker backdrop directly. Recreating the
    // intro ambient here makes transparent themes inherit its 900ms fade.
    if (requireSelection && !window.DoorpiIntro?.isHandoffActive?.() && !window.DoorpiIntro?.isRunning?.()) {
        window.DoorpiIntro?.startUserPickerAmbient?.();
    }
    const introHandoffClasses = window.DoorpiIntro?.isHandoffActive?.()
        ? (window.DoorpiIntro?.getUserPickerClasses?.() || [])
        : [];
    if (!overlay) {
        overlay = document.createElement('div');
        overlay.id = 'doorpiUserPicker';
        overlay.className = ['doorpi-user-overlay', ...introHandoffClasses].join(' ');

        // Controle de navegação forçado (Fase de Captura)
        overlay.addEventListener('keydown', (e) => {
            const active = document.activeElement || document.body;

            if (e.key === 'ArrowDown') {
                const isUserCard = active.closest('.doorpi-user-card');
                const isBackBtn = active.closest('#doorpiCloseUsers');

                if (isUserCard) {
                    e.preventDefault();
                    e.stopPropagation();
                    overlay.querySelector('.doorpi-power-btn')?.focus();
                } else if (isBackBtn) {
                    e.preventDefault();
                    e.stopPropagation();
                    overlay.querySelector('.doorpi-power-btn')?.focus();
                }
            } else if (e.key === 'ArrowUp') {
                const isPowerBtn = active.closest('.doorpi-power-btn');
                const isBackBtn = active.closest('#doorpiCloseUsers');

                if (isPowerBtn || isBackBtn) {
                    e.preventDefault();
                    e.stopPropagation();

                    const userCards = Array.from(overlay.querySelectorAll('.doorpi-user-card'));
                    if (userCards.length) {
                        const activeRect = active.getBoundingClientRect();
                        let bestCard = userCards[0];
                        let minDiff = Infinity;
                        userCards.forEach(c => {
                            const cRect = c.getBoundingClientRect();
                            const diff = Math.abs((cRect.left + cRect.width / 2) - (activeRect.left + activeRect.width / 2));
                            if (diff < minDiff) {
                                minDiff = diff;
                                bestCard = c;
                            }
                        });
                        overlay._doorpiUserCenterBehavior = 'smooth';
                        bestCard.focus({ preventScroll: true });
                    }
                }
            } else if (e.key === 'ArrowLeft' || e.key === 'ArrowRight') {
                const isUserCard = active.closest('.doorpi-user-card');
                if (isUserCard) {
                    e.preventDefault();
                    e.stopPropagation();
                    const userCards = Array.from(overlay.querySelectorAll('.doorpi-user-card'));
                    const currentIndex = userCards.indexOf(isUserCard);

                    if (currentIndex !== -1) {
                        overlay._doorpiUserCenterBehavior = 'smooth';
                        if (e.key === 'ArrowLeft') {
                            const prevIndex = currentIndex > 0 ? currentIndex - 1 : userCards.length - 1;
                            userCards[prevIndex].focus({ preventScroll: true });
                        } else {
                            const nextIndex = currentIndex < userCards.length - 1 ? currentIndex + 1 : 0;
                            userCards[nextIndex].focus({ preventScroll: true });
                        }
                    }
                }
            }
        }, true);

        document.body.appendChild(overlay);
    } else {
        overlay.className = ['doorpi-user-overlay', ...introHandoffClasses].join(' ');
    }

    const shouldBlockInheritedUserPickerActivation = (event = null) => {
        const now = performance.now();
        const type = event?.type || '';

        if (now < (overlay._doorpiUserPickerBlockUntil || 0)) return true;
        if (type === 'click' && suppressNextPointerClick) {
            suppressNextPointerClick = false;
            return true;
        }
        return false;
    };

    const handleUserPickerActivationGuard = (event) => {
        const now = performance.now();
        const type = event?.type || '';
        const isPointerStart = type === 'pointerdown' || type === 'mousedown' || type === 'touchstart';
        const isPointerEnd = type === 'pointerup' || type === 'mouseup' || type === 'touchend';

        if (isPointerStart) {
            pointerDownAfterOpen = true;
            if (now < blockInheritedActivationUntil) {
                suppressNextPointerClick = true;
                event.preventDefault();
                event.stopImmediatePropagation();
            }
            return;
        }

        if (isPointerEnd) {
            if (now < blockInheritedActivationUntil || (!pointerDownAfterOpen && now < blockStrayPointerReleaseUntil)) {
                suppressNextPointerClick = true;
                event.preventDefault();
                event.stopImmediatePropagation();
            }
            return;
        }

        if (shouldBlockInheritedUserPickerActivation(event)) {
            event.preventDefault();
            event.stopImmediatePropagation();
        }
    };

    const guardedActivationEvents = ['pointerdown', 'pointerup', 'mousedown', 'mouseup', 'touchstart', 'touchend', 'click'];
    if (overlay._doorpiUserPickerActivationGuard) {
        guardedActivationEvents.forEach(type => {
            overlay.removeEventListener(type, overlay._doorpiUserPickerActivationGuard, true);
        });
    }
    overlay._doorpiUserPickerActivationGuard = handleUserPickerActivationGuard;
    overlay._doorpiUserPickerBlockUntil = blockInheritedActivationUntil;
    guardedActivationEvents.forEach(type => {
        overlay.addEventListener(type, handleUserPickerActivationGuard, true);
    });

    overlay.dataset.required = requireSelection ? 'true' : 'false';
    overlay.dataset.returnToQuickPanel = (window._doorpiUserPickerReturnToQuickPanel && !requireSelection) ? 'true' : 'false';
    window._doorpiUserPickerReturnToQuickPanel = false;

    const activeSessionUserId = window._doorpiUserSessionReady
        ? String(window._doorpiCurrentUserId || '').toLowerCase()
        : '';
    const carouselItemCount = users.length + 1;
    const preferredFocusIndex = Math.max(0, Math.floor((carouselItemCount - 1) / 2));
    const orderedUsers = [...users];
    if (activeSessionUserId) {
        const activeUserIndex = orderedUsers.findIndex(user =>
            String(user.Id || '').toLowerCase() === activeSessionUserId
        );
        if (activeUserIndex >= 0 && activeUserIndex !== preferredFocusIndex) {
            const [activeUser] = orderedUsers.splice(activeUserIndex, 1);
            orderedUsers.splice(Math.min(preferredFocusIndex, orderedUsers.length), 0, activeUser);
        }
    }
    const cards = orderedUsers.map((user, idx) => {
        const isCurrent = !!activeSessionUserId && String(user.Id || '').toLowerCase() === activeSessionUserId;
        return `
        <button class="doorpi-user-card${isCurrent ? ' is-current' : ''}" data-user-id="${escapeHtml(user.Id)}" tabindex="0"${isCurrent ? ' aria-current="true"' : ''}>
            ${avatarMarkup(user)}
            <span class="doorpi-user-name">${escapeHtml(user.Name)}</span>
        </button>`;
    }).join('');


    const svgExit = `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor"><path d="M9 21H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h4"/><polyline points="16 17 21 12 16 7"/><line x1="21" y1="12" x2="9" y2="12"/></svg>`;
    const svgSleep = `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor"><path d="M21 12.79A9 9 0 1 1 11.21 3 7 7 0 0 0 21 12.79z"/></svg>`;
    const svgRestart = `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor"><polyline points="1 4 1 10 7 10"/><path d="M3.51 15a9 9 0 1 0 .49-4.84"/></svg>`;
    const svgShutdown = `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor"><path d="M18.36 6.64a9 9 0 1 1-12.73 0"/><line x1="12" y1="2" x2="12" y2="12"/></svg>`;
    overlay.innerHTML = `
            <div class="doorpi-user-panel">
                <div class="doorpi-user-clock" aria-live="off"></div>
                <div class="doorpi-user-main">
                    <div class="doorpi-panel-head">
                        <h2 class="doorpi-panel-title">${t('whoIsPlaying')}</h2>
                        <p class="doorpi-panel-sub">${t('welcomeBack')}</p>
                    </div>
                    <div class="doorpi-user-picker-layout">
                        <div class="doorpi-user-scroll-area">
                            <div class="doorpi-user-track">
                                <div class="doorpi-user-snap-spacer" aria-hidden="true"></div>
                                ${cards}
                                <button class="doorpi-user-card create-card" id="doorpiCreateUserCard" tabindex="0">
                                    <div class="doorpi-avatar"><div class="doorpi-create-user-icon">+</div></div>
                                    <span class="doorpi-user-name">${t('newUser')}</span>
                                </button>
                                <div class="doorpi-user-snap-spacer" aria-hidden="true"></div>
                            </div>
                        </div>
                    </div>
                </div>
                <div class="doorpi-user-footer">
                    ${requireSelection ? '' : `<button class="doorpi-manager-btn" id="doorpiCloseUsers" tabindex="0">${t('btnBackLabel')}</button>`}
                    <div class="doorpi-power-row">
                        <button class="doorpi-power-btn" id="doorpiExitApp" tabindex="0">${svgExit}${t('powerExit', 'Sair')}</button>
                        <div class="doorpi-power-sep"></div>
                        <button class="doorpi-power-btn" id="doorpiSuspend" tabindex="0">${svgSleep}${t('powerSuspend', 'Suspender')}</button>
                        <button class="doorpi-power-btn" id="doorpiRestart" tabindex="0">${svgRestart}${t('powerRestart', 'Reiniciar')}</button>
                        <button class="doorpi-power-btn p-danger" id="doorpiShutdown" tabindex="0">${svgShutdown}${t('powerShutdown', 'Desligar')}</button>
                    </div>
                </div>
            </div>`;

    const pickerClock = overlay.querySelector('.doorpi-user-clock');
    if (pickerClock) pickerClock.innerText = new Date().toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' });
    if (typeof applyI18n === 'function') applyI18n();
    overlay.style.display = 'flex';
    window.__doorpiInitialUiReady = true;
    window.dispatchEvent(new CustomEvent('doorpi:initial-ui-ready', { detail: { target: 'user-picker' } }));
    document.body.classList.add('user-picker-open');
    window.DoorpiIntro?.freezeUserPickerAmbient?.();

    // No retorno da criacao de perfil, o seletor deve estar composto antes de
    // remover o setup. Assim nunca existe um frame intermediario com a Home.
    if (window._doorpiSetupReturningToUserPicker === true) {
        window._doorpiSetupReturningToUserPicker = false;
        closeSetup?.({ force: true, skipHomeFocus: true });
    }

    if (document.activeElement && document.activeElement !== document.body) document.activeElement.blur();

    const hidePicker = (options = {}) => {
        overlay.style.display = 'none';
        document.body.classList.remove('user-picker-open');
        if (!window._userSwitching) window.DoorpiIntro?.finishHandoff?.({ fadeMs:180 });
        if (options?.returnToQuickPanel !== false && overlay.dataset.returnToQuickPanel === 'true' && overlay.dataset.required !== 'true') {
            overlay.dataset.returnToQuickPanel = 'false';
            window.DoorpiQuickPanel?.openMenu?.();
        }
    };

    let userCenterRaf = 0;
    let userCenterTargetLeft = null;
    let userCenterLastFrameAt = 0;
    const centerUserCard = (card, behavior = 'smooth') => {
        const scrollArea = overlay.querySelector('.doorpi-user-scroll-area');
        if (!card || !scrollArea || !scrollArea.contains(card)) return;
        const cardRect = card.getBoundingClientRect();
        const areaRect = scrollArea.getBoundingClientRect();
        const centerDelta = (cardRect.left + cardRect.width / 2) - (areaRect.left + areaRect.width / 2);
        const maxScrollLeft = Math.max(0, scrollArea.scrollWidth - scrollArea.clientWidth);
        const targetLeft = Math.max(0, Math.min(maxScrollLeft, scrollArea.scrollLeft + centerDelta));
        if (behavior !== 'smooth') {
            cancelAnimationFrame(userCenterRaf);
            userCenterRaf = 0;
            userCenterTargetLeft = null;
            userCenterLastFrameAt = 0;
            scrollArea.scrollLeft = targetLeft;
            return;
        }

        // Um único movimento acompanha o destino mais recente. Entradas rápidas
        // atualizam o alvo sem cancelar o frame atual ou trocar para scroll seco.
        userCenterTargetLeft = targetLeft;
        if (userCenterRaf) return;
        userCenterLastFrameAt = performance.now();
        const animate = frameTime => {
            const destination = userCenterTargetLeft;
            if (destination === null) {
                userCenterRaf = 0;
                return;
            }
            const elapsed = Math.max(1, Math.min(34, frameTime - userCenterLastFrameAt));
            userCenterLastFrameAt = frameTime;
            const distance = destination - scrollArea.scrollLeft;
            if (Math.abs(distance) <= 0.55) {
                scrollArea.scrollLeft = destination;
                userCenterTargetLeft = null;
                userCenterRaf = 0;
                return;
            }
            const follow = 1 - Math.exp(-elapsed / 58);
            scrollArea.scrollLeft += distance * follow;
            userCenterRaf = requestAnimationFrame(animate);
        };
        userCenterRaf = requestAnimationFrame(animate);
    };

    const takeUserCenterBehavior = () => {
        const behavior = overlay._doorpiUserCenterBehavior || 'smooth';
        overlay._doorpiUserCenterBehavior = '';
        return behavior;
    };

    const updateUserCarouselState = (focusedCard) => {
        const carouselCards = Array.from(overlay.querySelectorAll('.doorpi-user-track .doorpi-user-card'));
        const focusedIndex = carouselCards.indexOf(focusedCard);
        if (focusedIndex < 0) return;
        carouselCards.forEach((card, index) => {
            const distance = Math.abs(index - focusedIndex);
            const opacity = distance === 0
                ? 1
                : Math.max(0.82, 0.94 - ((distance - 1) * 0.04));
            card.style.setProperty('--doorpi-card-opacity', String(opacity));
        });
    };

    overlay._doorpiFocusInitialCard = (behavior = 'auto') => {
        const carouselCards = Array.from(overlay.querySelectorAll('.doorpi-user-track .doorpi-user-card'));
        const initialCard = overlay.querySelector('.doorpi-user-card.is-current')
            || carouselCards[preferredFocusIndex]
            || carouselCards[0];
        if (!initialCard) return false;
        initialCard.focus({ preventScroll: true });
        updateUserCarouselState(initialCard);
        centerUserCard(initialCard, behavior);
        return document.activeElement === initialCard;
    };

    overlay.querySelectorAll('[data-user-id]').forEach(btn => {
        btn.addEventListener('click', (event) => {
            if (shouldBlockInheritedUserPickerActivation(event)) {
                event.preventDefault();
                event.stopPropagation();
                return;
            }
            const user = users.find(u => String(u.Id) === String(btn.dataset.userId));
            const selectedUserId = String(btn.dataset.userId || '').toLowerCase();
            const currentUserId = String(window._doorpiCurrentUserId || '').toLowerCase();
            if (window._doorpiUserSessionReady === true && selectedUserId && selectedUserId === currentUserId) {
                window._pendingUserSwitchId = '';
                overlay.dataset.returnToQuickPanel = 'false';
                const batch = window.getDoorpiGamesPresentation?.();
                const target = window.DoorpiNavigation?.getEntryTarget?.('home');
                const ready = batch?.committed && batch.profileId === String(window._doorpiCurrentUserId || '') &&
                    target && (batch.count === 0 || !target.classList.contains('add-card'));
                if (!ready) _userSwitchFadeOut({ mode: 'initial', user, reuseCurrentLibrary: true });
                hidePicker({ returnToQuickPanel: false });
                if (ready) requestAnimationFrame(() => {
                    window.DoorpiNavigation?.enter('home');
                    window.scheduleDoorpiExtensionUpdateCheck?.();
                });
                else void _userSwitchFadeIn({ mode: 'initial', showTransition: true });
                return;
            }
            if (user?.HasPin || user?.hasPin) {
                showUserPinPrompt(user);
                return;
            }
            window._pendingUserSwitchId = btn.dataset.userId;
            postToHost({ action: 'selectUser', userId: btn.dataset.userId });
        });
        // Quando a navegação for feita pelo ponteiro (mouse/toque)
        btn.addEventListener('focus', () => {
            updateUserCarouselState(btn);
            centerUserCard(btn, takeUserCenterBehavior());
        });
    });

    const createUserCard = overlay.querySelector('#doorpiCreateUserCard');
    createUserCard?.addEventListener('focus', () => {
        updateUserCarouselState(createUserCard);
        centerUserCard(createUserCard, takeUserCenterBehavior());
    });
    createUserCard?.addEventListener('click', (event) => {
        if (shouldBlockInheritedUserPickerActivation(event)) {
            event.preventDefault();
            event.stopPropagation();
            return;
        }
        hidePicker();
        openCreateUserDialog();
    });

    overlay.querySelector('#doorpiCloseUsers')?.addEventListener('click', hidePicker);
    window._doorpiCloseUserPicker = function () {
        if (overlay.dataset.required === 'true') return false;
        hidePicker();
        return true;
    };

    overlay.querySelector('#doorpiExitApp')?.addEventListener('click', () => postToHost({ action: 'exitApp' }));
    overlay.querySelector('#doorpiSuspend')?.addEventListener('click', () => postToHost({ action: 'suspendSystem' }));
    overlay.querySelector('#doorpiRestart')?.addEventListener('click', () => postToHost({ action: 'restartSystem' }));
    overlay.querySelector('#doorpiShutdown')?.addEventListener('click', () => postToHost({ action: 'shutdownSystem' }));

    requestAnimationFrame(() => requestAnimationFrame(() => {
        overlay._doorpiFocusInitialCard?.('auto');
        window.resetDoorpiGamepadInputState?.();
        try {
            postToHost({
                action: 'doorpiHomeInteractiveReady',
                mode: requireSelection ? 'user-picker-required' : 'user-picker',
                activeTag: document.activeElement?.tagName || '',
                activeId: document.activeElement?.id || '',
                activeClass: document.activeElement?.className || ''
            });
        } catch { }
    }));
}

    function openCreateUserDialog() {
        window.closeDoorpiTopOverlay?.(true);
        if (typeof openSetup === 'function') {
            openSetup(true);
        }
    }

    function filterStorageProgramsByName(programs, query) {
        const normalize = value => String(value ?? '').normalize('NFD').replace(/\p{M}/gu, '').trim().toLowerCase();
        const term = normalize(query);
        return term ? programs.filter(program => normalize(program.name).includes(term)) : programs;
    }

    window.DoorpiQuickPanel = (() => {
        let doorpiStatus = null;
        let windowsStatus = null;
        let gpuStatus = null;
        let bluetoothStatus = null;
        let wifiStatus = null;
        let soundStatus = null;
        let storageStatus = null;
        let storagePrograms = null;
        let storageProgramQuery = '';
        let storageView = 'overview';
        let selectedStorageRoot = '';
        let selectedStorageCategoryKey = 'applications';
        let selectedStorageProgramId = '';
        let pendingUninstallId = '';
        let uninstallStatus = null;
        const expandedStorageCategories = new Set(['games', 'applications', 'doorpi']);
        let section = null;
        let updateView = 'hub';
        let connectivityView = 'hub';
        let depth = 'menu';
        let bluetoothPatchTimer = 0;

        function ensureStyles() {
            if (document.getElementById('doorpiQuickPanelStyles')) return;
            const s = document.createElement('style');
            s.id = 'doorpiQuickPanelStyles';
            s.textContent = `
                .doorpi-quick-panel {
                    position: fixed;
                    inset: 0;
                    z-index: 16000;
                    display: none;
                    align-items: stretch;
                    justify-content: flex-start;
                    --dq-sidebar-width: calc(480 * var(--doorpi-shell-unit));
                    background: var(--doorpi-shell-background);
                    backdrop-filter: none;
                    -webkit-backdrop-filter: none;
                    color: var(--doorpi-shell-ink);
                    font-family: inherit;
                    padding: 0;
                    box-sizing: border-box;
                    overflow: hidden;
                }
                .doorpi-quick-panel *, .doorpi-quick-panel *::before, .doorpi-quick-panel *::after { box-sizing: border-box; }
                .doorpi-quick-panel.visible { display: flex; }
                .doorpi-quick-panel.has-opened .dq-sidebar {
                    animation: none;
                }
                .doorpi-quick-panel.is-menu-only {
                    background: rgba(3,5,10,.62);
                    backdrop-filter: none;
                    -webkit-backdrop-filter: none;
                    pointer-events: none;
                }
                .dq-sidebar {
                    width: var(--dq-sidebar-width);
                    flex: 0 0 var(--dq-sidebar-width);
                    max-width: 48vw;
                    min-width: 0;
                    padding: clamp(18px, 2.6vh, 40px) calc(26 * var(--doorpi-shell-unit));
                    margin:clamp(16px, 2vh, 48px);
                    border: 1px solid var(--doorpi-shell-edge);
                    border-radius:12px;
                    background: linear-gradient(165deg, #181b24, #11141c 70%);
                    backdrop-filter: none;
                    -webkit-backdrop-filter: none;
                    box-shadow: 18px 0 56px rgba(0,0,0,.24);
                    display: flex;
                    flex-direction: column;
                    gap: clamp(7px, 1.2vh, 22px);
                    overflow-y: auto;
                    scroll-padding-block: 6px;
                    transform-origin: left center;
                    animation: dqSidebarIn var(--doorpi-shell-motion-panel) cubic-bezier(.22,1,.36,1) both;
                    pointer-events: auto;
                }
                @keyframes dqSidebarIn {
                    from { opacity: 0; transform: translateX(-24px); }
                    to { opacity: 1; transform: translateX(0); }
                }
                .dq-brand { display:grid; gap:6px; padding:0 .85rem clamp(6px, 1vh, 16px); }
                .dq-brand-name { color:var(--doorpi-shell-muted); font-size:max(12px, calc(12 * var(--doorpi-shell-unit))); font-weight:500; letter-spacing:.22em; }
                .dq-title { margin:0; font-size:calc(28 * var(--doorpi-shell-unit)); line-height:1.15; font-weight:500; letter-spacing:-.02em; }
                .dq-menu { display:flex; flex-direction:column; gap:2px; margin:0; flex-shrink:0; }
                .dq-menu + .dq-menu { padding-top:clamp(6px, 1.1vh, 16px); border-top:1px solid var(--doorpi-shell-edge); }
                .dq-sidebar-bottom { margin-top:auto; }
                .dq-menu-group-title {
                    margin:0 0 2px;
                    padding-inline:.85rem;
                    color:var(--doorpi-shell-muted);
                    font-size:clamp(13px, calc(14 * var(--doorpi-shell-unit)), 21px);
                    font-weight:600;
                    letter-spacing:.06em;
                    line-height:1.25;
                }
                .dq-menu-btn {
                    min-height: clamp(42px, 5.1vh, 84px);
                    border: 1px solid transparent;
                    border-radius: 4px;
                    background: transparent;
                    color: var(--doorpi-shell-ink);
                    font: inherit;
                    text-align: left;
                    display: flex;
                    align-items: center;
                    justify-content: space-between;
                    gap: 8px;
                    padding: 5px .85rem;
                    outline: none;
                    cursor: pointer;
                }
                .dq-menu-btn.active { background:#2b2c3c; color:var(--doorpi-shell-ink); border-color:var(--doorpi-shell-edge); box-shadow:inset 2px 0 0 var(--doorpi-shell-accent); }
                .dq-menu-btn.nav-focused-el, .dq-menu-btn:focus {
                    background: var(--doorpi-shell-focus-fill);
                    color: var(--doorpi-shell-ink);
                    border-color: var(--doorpi-shell-focus);
                    box-shadow: inset 2px 0 var(--doorpi-shell-focus);
                }
                .dq-menu-label { min-width:0; overflow-wrap:anywhere; font-size:max(18px, calc(21 * var(--doorpi-shell-unit))); font-weight:550; line-height:1.2; }
                .dq-menu-trailing, .dq-menu-open { display:flex; align-items:center; gap:.45em; flex:none; }
                .dq-menu-open { visibility:hidden; color:inherit; white-space:nowrap; font-size:clamp(13px, calc(14 * var(--doorpi-shell-unit)), 21px); font-weight:600; }
                .dq-menu-btn:focus .dq-menu-open { visibility:visible; }
                .dq-menu-open .gp-face-btn {
                    transition:none;
                    color:inherit !important;
                    border-color:currentColor !important;
                    background:transparent !important;
                    box-shadow:none !important;
                }
                .dq-dot { width:clamp(8px, .55vw, 20px); height:clamp(8px, .55vw, 20px); flex-shrink:0; border-radius:50%; background:#ffd58e; }
                @media (max-width: 680px) {
                    .doorpi-quick-panel.is-menu-only .dq-sidebar { max-width:calc(100vw - 32px); }
                    .dq-menu-open > span:last-child { display:none; }
                }
` +
                `                .dq-content {
                    flex: 1;
                    min-width: 0;
                    max-width: calc(100vw - var(--dq-sidebar-width));
                    padding: clamp(42px, 5vh, 72px) clamp(38px, 4.5vw, 86px);
                    display: flex;
                    flex-direction: column;
                    gap: 18px;
                    overflow-x: hidden;
                    overflow-y: auto;
                    scrollbar-width: none;
                    animation: dqContentIn var(--doorpi-shell-motion-feedback) ease both;
                }
                .dq-content::-webkit-scrollbar { display:none; }
                @keyframes dqContentIn { from { opacity:.35; transform:translateX(-10px); } to { opacity:1; transform:none; } }
                .dq-kicker { color:var(--doorpi-shell-muted); font-size:max(12px, calc(12 * var(--doorpi-shell-unit))); font-weight:600; letter-spacing:.14em; text-transform:uppercase; }
                .dq-heading { margin:0; font-size:calc(36 * var(--doorpi-shell-unit)); line-height:1.12; font-weight:400; letter-spacing:-.02em; }
                .dq-sub { margin:0; max-width:48ch; color:var(--doorpi-shell-muted); line-height:1.45; font-size:max(17px, calc(18 * var(--doorpi-shell-unit))); }
                .dq-grid { display:grid; grid-template-columns: repeat(3, minmax(220px, 1fr)); gap:16px; width:100%; max-width:980px; margin-top:12px; }
                .dq-grid.connectivity-grid {
                    grid-template-columns: minmax(0, 360px);
                    width: min(100%, 380px);
                    max-width: 380px;
                    justify-content: start;
                }
                .dq-card, .dq-action {
                    border:1px solid var(--doorpi-shell-edge);
                    border-radius:var(--doorpi-shell-radius);
                    background:var(--doorpi-shell-surface);
                    color:var(--doorpi-shell-ink);
                    font:inherit;
                    text-align:left;
                    outline:none;
                    cursor:pointer;
                    transition:transform .18s, background .18s, border-color .18s;
                }
                .dq-card { min-height:178px; padding:22px; display:flex; flex-direction:column-reverse; justify-content:space-between; gap:22px; }
                .dq-grid.connectivity-grid .dq-card {
                    flex-direction: column;
                    justify-content: flex-start;
                    min-height: 150px;
                }
                .dq-action { min-height:60px; padding:0 18px; display:flex; align-items:center; justify-content:space-between; gap:14px; }
                .dq-card.nav-focused-el, .dq-action.nav-focused-el, .dq-card:focus, .dq-action:focus {
                    transform:translateY(-2px);
                    background:var(--doorpi-shell-focus-fill);
                    border-color:var(--doorpi-shell-focus);
                    box-shadow:0 0 0 2px var(--doorpi-shell-focus), inset 0 1px 0 #ffffff24;
                }
                .dq-card h3 { margin:0; font-size:max(20px, calc(22 * var(--doorpi-shell-unit))); font-weight:600; line-height:1.2; }
                .dq-card p { margin:7px 0 0; color:var(--doorpi-shell-muted); font-size:max(17px, calc(17 * var(--doorpi-shell-unit))); line-height:1.4; max-width:32ch; }
                .dq-pill { display:inline-flex; align-self:flex-start; padding:0 0 5px; border-radius:0; background:transparent; color:rgba(255,255,255,.58); box-shadow:inset 0 -1px 0 rgba(255,255,255,.24); font-size:.66rem; font-weight:750; letter-spacing:.11em; text-transform:uppercase; }
                .dq-pill.warn { background:transparent; color:rgba(255,226,164,.78); box-shadow:inset 0 -1px 0 rgba(255,226,164,.32); }
                .dq-pill.err { background:transparent; color:rgba(244,168,168,.82); box-shadow:inset 0 -1px 0 rgba(244,168,168,.32); }
                .dq-panel { width:100%; max-width:1040px; border:1px solid rgba(255,255,255,.1); border-left:3px solid rgba(255,255,255,.52); border-radius:8px; background:linear-gradient(105deg,rgba(255,255,255,.06),rgba(255,255,255,.016) 78%); padding:clamp(20px,2vw,30px); }
                .dq-tabs { display:flex; gap:26px; margin:4px 0 8px; border-bottom:1px solid rgba(255,255,255,.09); }
                .dq-tab { min-height:44px; padding:0 2px; border:0; border-bottom:2px solid transparent; background:transparent; color:rgba(255,255,255,.48); font:inherit; font-weight:560; outline:none; cursor:pointer; }
                .dq-tab.active { color:#fff; border-bottom-color:#fff; }
                .dq-tab.nav-focused-el, .dq-tab:focus { color:#fff; border-bottom-color:#fff; text-shadow:0 0 14px rgba(255,255,255,.2); }
                .dq-update-tabs { width:100%; max-width:1040px; display:grid; grid-template-columns:repeat(3,minmax(0,1fr)); gap:0; margin:6px 0 4px; }
                .dq-update-tabs .dq-tab { min-width:0; min-height:66px; padding:10px 16px 12px; display:flex; align-items:flex-start; justify-content:space-between; gap:12px; text-align:left; }
                .dq-update-tabs .dq-tab strong { padding-top:3px; color:inherit; font-size:.94rem; font-weight:620; overflow:hidden; text-overflow:ellipsis; white-space:nowrap; }
                .dq-update-tabs .dq-pill { flex:0 0 auto; max-width:48%; overflow:hidden; text-overflow:ellipsis; white-space:nowrap; }
                .dq-update-tabs .dq-tab.active { background:linear-gradient(180deg,rgba(255,255,255,.05),transparent); }
                .dq-update-tabs .dq-tab.nav-focused-el, .dq-update-tabs .dq-tab:focus { background:rgba(255,255,255,.075); text-shadow:none; }
                .dq-meta { display:flex; flex-wrap:wrap; gap:10px 18px; color:rgba(255,255,255,.55); font-size:.9rem; margin-top:10px; }
                .dq-list { display:grid; gap:8px; margin-top:12px; }
                .dq-update-row { display:flex; justify-content:space-between; gap:14px; padding:9px 0; border-top:1px solid rgba(255,255,255,.07); color:rgba(255,255,255,.72); }
                .dq-release-notes { margin-top:16px; padding:0 16px 2px; border:1px solid rgba(255,255,255,.08); border-radius:7px; background:rgba(4,7,15,.16); }
                .dq-release-head { min-height:46px; display:flex; align-items:center; background:linear-gradient(180deg,rgba(25,29,43,.99),rgba(20,24,36,.96)); color:rgba(255,255,255,.72); font-size:.7rem; font-weight:740; letter-spacing:.1em; text-transform:uppercase; }
                .dq-release-entry { padding:13px 0 15px; border-top:1px solid rgba(255,255,255,.07); }
                .dq-release-title { display:flex; align-items:baseline; gap:9px; color:#fff; font-size:.96rem; font-weight:630; }
                .dq-release-version { color:rgba(255,255,255,.42); font-size:.75rem; font-weight:600; }
                .dq-release-entry ul { display:grid; gap:7px; margin:9px 0 0; padding-left:19px; color:rgba(255,255,255,.64); font-size:.86rem; line-height:1.44; }
                .dq-update-progress { display:grid; gap:7px; padding:10px 0; border-top:1px solid rgba(255,255,255,.07); }
                .dq-update-progress-head { display:flex; align-items:flex-start; justify-content:space-between; gap:16px; color:rgba(255,255,255,.74); }
                .dq-update-progress-title { min-width:0; line-height:1.35; }
                .dq-update-progress-state { flex:0 0 auto; color:rgba(255,255,255,.52); font-size:.82rem; }
                .dq-update-progress-state.restart { color:#ffd872; }
                .dq-progress-track { height:4px; overflow:hidden; border-radius:2px; background:rgba(255,255,255,.10); }
                .dq-progress-fill { height:100%; width:var(--progress); background:rgba(255,255,255,.72); transition:width .18s linear; }
                .dq-update-directory { display:grid; gap:3px; width:min(100%,860px); margin-top:12px; }
                .dq-update-entry { min-height:76px; padding:11px 15px; display:grid; grid-template-columns:minmax(0,1fr) auto 18px; align-items:center; gap:16px; border:1px solid transparent; border-radius:7px; background:transparent; }
                .dq-update-entry::after { content:'›'; color:rgba(255,255,255,.28); font-size:1.25rem; }
                .dq-update-entry > div { min-width:0; }
                .dq-update-entry h3 { font-size:1rem; font-weight:580; }
                .dq-update-entry p { max-width:none; margin-top:4px; font-size:.8rem; }
                .dq-update-entry .dq-pill { justify-self:end; }
                .dq-update-entry.nav-focused-el,.dq-update-entry:focus { transform:translateX(6px); background:rgba(255,255,255,.11); border-color:rgba(255,255,255,.7); }
                .dq-actions { display:grid; grid-template-columns: repeat(2, minmax(210px, 1fr)); gap:12px; width:100%; max-width:740px; margin-top:6px; }
                .dq-power-list { display: flex; flex-direction: column; gap: 12px; width:100%; max-width: 540px; margin-top: 12px; }
                .dq-power-list .dq-action { width: 100%; justify-content: flex-start; gap: 18px; min-height: 64px; font-size: 1.05rem; }
                .dq-power-list .dq-action-ico { color: rgba(255,255,255,0.4); transition: color 0.18s; }
                .dq-power-list .dq-action:focus .dq-action-ico, .dq-power-list .dq-action:hover .dq-action-ico { color: #fff; }
                .dq-power-list .dq-action.danger .dq-action-ico { color: #ff9696; }
                .dq-actions.windows-update-actions {
                    grid-template-areas:
                        "verify install"
                        "manual restart";
                    align-items: stretch;
                }
                .dq-action.verify { grid-area: verify; }
                .dq-action.manual { grid-area: manual; }
                .dq-action.install { grid-area: install; }
                .dq-action.restart { grid-area: restart; }
                .dq-action-label { min-width:0; overflow:hidden; text-overflow:ellipsis; white-space:nowrap; }
                .dq-action-ico { width:22px; height:22px; flex:0 0 auto; display:flex; align-items:center; justify-content:center; }
                .dq-action-ico svg { width:22px; height:22px; stroke-width:1.9; }
                .dq-spin { animation: dqSpin .9s linear infinite; }
                @keyframes dqSpin { to { transform: rotate(360deg); } }
                .dq-action.primary { background:rgba(255,255,255,.88); color:#090914; }
                .dq-action.danger { border-color:rgba(255,120,120,.28); color:#ffc4c4; }
                .dq-action.compact { min-height:48px; font-size:.92rem; }
                .dq-action[disabled] { opacity:.38; cursor:default; pointer-events:none; }
                .dq-action[data-busy="true"] { opacity:.72; cursor:default; }
                .dq-app-grid { display:grid; grid-template-columns:repeat(auto-fit, minmax(220px, 1fr)); gap:16px; width:100%; max-width:980px; margin-top:4px; }
                .dq-app-card {
                    min-height:248px;
                    border:1px solid rgba(255,255,255,.10);
                    border-radius:8px;
                    background:rgba(255,255,255,.035);
                    color:#fff;
                    outline:none;
                    cursor:pointer;
                    padding:16px 16px 18px;
                    display:flex;
                    flex-direction:column;
                    justify-content:flex-start;
                    gap:16px;
                    text-align:left;
                    transition:transform .18s, background .18s, border-color .18s, box-shadow .18s;
                    overflow:hidden;
                }
                .dq-app-card.nav-focused-el, .dq-app-card:focus {
                    transform:translateY(-2px);
                    background:rgba(255,255,255,.095);
                    border-color:rgba(255,255,255,.58);
                    box-shadow:0 18px 42px rgba(0,0,0,.32);
                }
                .dq-app-art {
                    min-height:132px;
                    border-radius:8px;
                    background:rgba(255,255,255,.045);
                    display:flex;
                    align-items:center;
                    justify-content:center;
                    overflow:hidden;
                    box-shadow:inset 0 1px 0 rgba(255,255,255,.06), 0 18px 28px rgba(0,0,0,.16);
                }
                .dq-app-art img { width:min(72%, 108px); height:min(72%, 108px); object-fit:contain; filter:drop-shadow(0 14px 28px rgba(0,0,0,.34)); }
                .dq-app-cover { width:100%; height:100%; background-size:contain; background-repeat:no-repeat; background-position:center; filter:drop-shadow(0 14px 24px rgba(0,0,0,.24)); transform:scale(1.03); }
                .dq-app-fallback { width:58px; height:58px; border-radius:16px; display:flex; align-items:center; justify-content:center; background:rgba(255,255,255,.14); font-weight:800; letter-spacing:.04em; }
                .dq-app-copy { display:grid; gap:6px; align-content:start; }
                .dq-app-name { font-size:1rem; font-weight:650; line-height:1.24; overflow:hidden; }
                .dq-app-meta { color:rgba(255,255,255,.58); font-size:.78rem; line-height:1.38; }
                .dq-app-add { border-style:dashed; }
                .dq-app-add .dq-app-art { background:none; box-shadow:none; min-height:132px; }
                .dq-app-add .dq-app-fallback { width:62px; height:62px; background:#fff; color:#0d1018; box-shadow:0 12px 28px rgba(255,255,255,.18); }
                .dq-gpu-guidance { max-width:1040px; display:grid; gap:8px; padding-left:14px; border-left:2px solid rgba(255,255,255,.38); }
                .dq-gpu-guidance p { margin:0; color:rgba(255,255,255,.56); font-size:.86rem; line-height:1.42; }
                .dq-gpu-guidance strong { color:rgba(255,255,255,.84); font-weight:650; }
                .dq-windows-guidance { max-width:1040px; padding-left:14px; border-left:2px solid rgba(255,255,255,.38); }
                .dq-windows-guidance p { margin:0; color:rgba(255,255,255,.58); font-size:.86rem; line-height:1.42; }
                .dq-windows-guidance strong { color:rgba(255,255,255,.86); font-weight:650; }
                .dq-storage-tabs { width:min(100%,1040px); display:flex; gap:8px; }
                .dq-storage-tab, .dq-drive-tab {
                    min-height:46px; padding:0 16px; border:1px solid rgba(255,255,255,.1); border-radius:7px;
                    background:rgba(255,255,255,.035); color:rgba(255,255,255,.62); font:inherit; outline:none; cursor:pointer;
                }
                .dq-storage-tab.active, .dq-drive-tab.active { color:#fff; background:rgba(255,255,255,.12); border-color:rgba(255,255,255,.42); }
                .dq-storage-tab:focus, .dq-drive-tab:focus { color:#fff; border-color:#fff; box-shadow:0 0 0 2px rgba(255,255,255,.14); }
                .dq-drive-tabs { width:min(100%,1040px); min-width:0; display:flex; flex-wrap:nowrap; gap:10px; overflow-x:auto; overflow-y:hidden; padding:clamp(6px,.5vw,9px) 4px; scroll-padding-inline:4px; scrollbar-width:none; }
                .dq-drive-tabs::-webkit-scrollbar { display:none; }
                .dq-drive-tab { flex:0 0 clamp(230px,18vw,310px); min-width:0; min-height:72px; padding:10px 14px; display:grid; grid-template-columns:40px minmax(0,1fr); align-items:center; gap:12px; text-align:left; color:#fff; transition:background-color .13s ease,border-color .13s ease,transform .13s ease; }
                .dq-drive-tab.active { background:rgba(255,255,255,.075); border-color:rgba(255,255,255,.25); }
                .dq-drive-tab:focus,.dq-drive-tab.nav-focused-el { background:rgba(255,255,255,.14); border-color:#fff; box-shadow:inset 3px 0 0 #fff,0 10px 22px rgba(0,0,0,.22); transform:translateY(-1px); }
                .dq-drive-tab.compact { flex-basis:clamp(190px,15vw,250px); min-height:56px; grid-template-columns:32px minmax(0,1fr); padding:7px 11px; gap:9px; }
                .dq-storage-drive-art { width:40px; height:40px; display:grid; place-items:center; color:rgba(255,255,255,.76); }
                .dq-storage-drive-art svg { display:block; width:100%; height:100%; }
                .dq-drive-tab.compact .dq-storage-drive-art { width:32px; height:32px; }
                .dq-storage-drive-copy { min-width:0; display:grid; gap:3px; }
                .dq-storage-drive-copy strong,.dq-storage-drive-copy small { min-width:0; overflow:hidden; text-overflow:ellipsis; white-space:nowrap; }
                .dq-storage-drive-copy strong { color:rgba(255,255,255,.92); font-size:.84rem; font-weight:650; }
                .dq-storage-drive-copy small { color:rgba(255,255,255,.54); font-size:.67rem; }
                .dq-storage-drive-track { display:block; height:4px; margin-top:2px; border-radius:3px; background:rgba(255,255,255,.12); overflow:hidden; }
                .dq-storage-drive-track i { display:block; height:100%; background:#65afea; }
                .dq-storage-summary { width:min(100%,1040px); display:grid; grid-template-columns:repeat(4,minmax(0,1fr)); gap:10px; }
                .dq-storage-stat { padding:15px 16px; border:1px solid rgba(255,255,255,.08); border-radius:8px; background:rgba(255,255,255,.045); }
                .dq-storage-stat span { display:block; color:rgba(255,255,255,.48); font-size:.72rem; letter-spacing:.08em; text-transform:uppercase; }
                .dq-storage-stat strong { display:block; margin-top:7px; font-size:1.18rem; font-weight:620; white-space:nowrap; }
                .dq-storage-bar { width:min(100%,1040px); height:13px; display:flex; overflow:hidden; border-radius:7px; background:rgba(255,255,255,.09); }
                .dq-storage-segment { min-width:0; height:100%; border-right:1px solid rgba(5,7,14,.55); }
                .dq-storage-segment.games { background:#8277aa; }
                .dq-storage-segment.applications { background:#6689a1; }
                .dq-storage-segment.doorpi { background:#5f8d82; }
                .dq-storage-segment.windows { background:#9b8964; }
                .dq-storage-segment.other { background:#8d6f68; }
                .dq-storage-segment.available { background:rgba(255,255,255,.30); }
                .dq-storage-segment.reading { background:repeating-linear-gradient(135deg, rgba(255,255,255,.08) 0 6px, rgba(255,255,255,.15) 6px 12px); }
                .dq-storage-legend { width:min(100%,1040px); display:flex; flex-wrap:wrap; gap:8px 18px; color:rgba(255,255,255,.56); font-size:.78rem; }
                .dq-storage-legend-item { display:inline-flex; align-items:center; gap:7px; }
                .dq-storage-legend-dot { width:9px; height:9px; border-radius:50%; flex:0 0 auto; }
                .dq-storage-legend-dot.games { background:#8277aa; }
                .dq-storage-legend-dot.applications { background:#6689a1; }
                .dq-storage-legend-dot.doorpi { background:#5f8d82; }
                .dq-storage-legend-dot.windows { background:#9b8964; }
                .dq-storage-legend-dot.other { background:#8d6f68; }
                .dq-storage-legend-dot.available { background:rgba(255,255,255,.42); }
                .dq-storage-legend-dot.reading { background:rgba(255,255,255,.14); border:1px dashed rgba(255,255,255,.42); }
                .dq-storage-list, .dq-program-list { width:min(100%,1040px); display:grid; gap:7px; }
                .dq-storage-category, .dq-program-row { width:100%; border:1px solid rgba(255,255,255,.075); border-radius:7px; background:rgba(255,255,255,.035); color:#fff; }
                .dq-storage-category-head, .dq-program-main { width:100%; min-height:58px; padding:10px 14px; border:0; background:transparent; color:inherit; font:inherit; outline:none; display:grid; grid-template-columns:minmax(0,1fr) auto; align-items:center; gap:14px; text-align:left; cursor:pointer; }
                .dq-storage-category-head:focus, .dq-program-main:focus, .dq-program-action:focus { background:rgba(255,255,255,.12); box-shadow:inset 2px 0 0 #fff; }
                .dq-storage-name, .dq-program-name { font-weight:610; }
                .dq-storage-value { color:rgba(255,255,255,.72); font-variant-numeric:tabular-nums; }
                .dq-storage-children { padding:0 14px 10px 30px; display:grid; gap:5px; }
                .dq-storage-child { min-height:32px; display:grid; grid-template-columns:minmax(0,1fr) auto; align-items:center; gap:12px; color:rgba(255,255,255,.61); border-top:1px solid rgba(255,255,255,.055); padding-top:5px; }
                .dq-storage-grandchildren { grid-column:1 / -1; display:grid; gap:3px; padding-left:18px; color:rgba(255,255,255,.48); font-size:.84rem; }
                .dq-storage-grandchild { display:flex; justify-content:space-between; gap:12px; }
                .dq-storage-state { margin-left:8px; color:rgba(255,255,255,.36); font-size:.74rem; font-weight:500; }
                .dq-program-main[disabled] { opacity:.55; cursor:default; }
                .dq-program-copy { min-width:0; display:grid; gap:4px; }
                .dq-program-meta { color:rgba(255,255,255,.46); font-size:.78rem; white-space:nowrap; overflow:hidden; text-overflow:ellipsis; }
                .dq-program-intent { display:grid; justify-items:end; gap:3px; }
                .dq-program-intent small { color:rgba(255,255,255,.48); font-size:.68rem; font-weight:620; }
                .dq-program-main[disabled] .dq-program-intent small { color:rgba(255,255,255,.36); }
                .dq-program-confirm { padding:0 14px 12px; display:grid; grid-template-columns:1fr 1fr; gap:8px; }
                .dq-program-action { min-height:46px; border:1px solid rgba(255,255,255,.12); border-radius:6px; background:rgba(255,255,255,.07); color:#fff; font:inherit; outline:none; cursor:pointer; }
                .dq-program-action.danger { border-color:rgba(255,255,255,.18); color:#fff; }
                .dq-storage-toolbar { width:min(100%,1040px); display:flex; justify-content:space-between; gap:10px; align-items:center; }
                .dq-storage-message { color:rgba(255,255,255,.58); font-size:.86rem; }
                .dq-storage-console { width:min(100%,1120px); min-height:0; display:grid; grid-template-columns:minmax(310px,.82fr) minmax(430px,1.18fr); gap:clamp(16px,2vw,28px); align-items:stretch; }
                .dq-storage-capacity-panel, .dq-storage-category-panel { min-height:0; border:1px solid rgba(255,255,255,.09); border-radius:9px; background:linear-gradient(145deg,rgba(255,255,255,.055),rgba(255,255,255,.014) 76%); }
                .dq-storage-capacity-panel { padding:clamp(19px,2vw,30px); display:flex; flex-direction:column; gap:18px; }
                .dq-storage-capacity-main { display:grid; gap:3px; }
                .dq-storage-capacity-main span { color:rgba(255,255,255,.43); font-size:.69rem; font-weight:720; letter-spacing:.11em; text-transform:uppercase; }
                .dq-storage-capacity-main strong { font-size:clamp(2rem,3vw,3.45rem); font-weight:350; line-height:1.05; }
                .dq-storage-capacity-main small { color:rgba(255,255,255,.52); font-size:.82rem; }
                .dq-storage-console .dq-storage-summary { width:100%; grid-template-columns:repeat(3,minmax(0,1fr)); gap:10px; }
                .dq-storage-console .dq-storage-stat { padding:10px 0; border:0; border-top:1px solid rgba(255,255,255,.08); border-radius:0; background:none; }
                .dq-storage-console .dq-storage-stat strong { font-size:.96rem; }
                .dq-storage-console .dq-storage-bar { width:100%; height:18px; border-radius:5px; }
                .dq-storage-console .dq-storage-legend { width:100%; gap:7px 15px; }
                .dq-storage-console .dq-storage-legend-dot { width:12px; height:4px; border-radius:1px; }
                .dq-storage-console .dq-storage-toolbar { width:100%; margin-top:auto; padding-top:12px; border-top:1px solid rgba(255,255,255,.07); }
                .dq-storage-category-panel { padding:clamp(14px,1.5vw,22px); display:flex; flex-direction:column; overflow:hidden; }
                .dq-storage-category-title { display:flex; justify-content:space-between; align-items:end; gap:16px; padding:2px 4px 13px; }
                .dq-storage-category-title strong { font-size:1.06rem; font-weight:590; }
                .dq-storage-category-title span { color:rgba(255,255,255,.42); font-size:.73rem; }
                .dq-storage-category-panel .dq-storage-list { width:100%; min-height:0; overflow-y:auto; scrollbar-width:none; }
                .dq-storage-category-panel .dq-storage-list::-webkit-scrollbar { display:none; }
                .dq-storage-category-panel .dq-storage-category { border-color:transparent; background:transparent; }
                .dq-storage-category-panel .dq-storage-category-head { min-height:54px; border-radius:6px; }
                .dq-storage-program-shell { width:min(100%,1120px); min-height:0; display:flex; flex-direction:column; gap:10px; }
                .dq-content.dq-storage-page { padding-inline:clamp(28px,3vw,58px); }
                .dq-storage-unified { width:min(100%,1680px); min-height:680px; flex:0 0 auto; display:grid; grid-template-columns:minmax(420px,.92fr) minmax(560px,1.08fr); gap:clamp(18px,2vw,30px); overflow:visible; }
                .dq-storage-overview-stack { min-width:0; min-height:0; display:grid; grid-template-rows:auto minmax(0,1fr); gap:10px; }
                .dq-storage-unified .dq-storage-capacity-panel, .dq-storage-unified .dq-storage-category-panel, .dq-storage-unified .dq-storage-program-shell { width:100%; min-height:0; }
                .dq-storage-unified .dq-storage-capacity-panel { padding:16px; gap:12px; }
                .dq-storage-unified .dq-storage-category-panel { padding:11px; }
                .dq-storage-unified .dq-storage-program-shell { padding:17px; border:1px solid rgba(255,255,255,.09); border-radius:9px; background:linear-gradient(145deg,rgba(255,255,255,.055),rgba(255,255,255,.014) 76%); overflow:hidden; }
                .dq-storage-unified .dq-storage-category-title { min-height:44px; }
                .dq-storage-unified .dq-storage-category-title > span { display:grid; gap:3px; }
                .dq-storage-unified .dq-storage-category-title small { color:rgba(255,255,255,.42); font-size:.7rem; }
                .dq-program-list { min-height:0; flex:1; overflow-y:auto; overscroll-behavior:contain; scrollbar-width:thin; scrollbar-color:rgba(255,255,255,.2) transparent; }
                .dq-program-list::-webkit-scrollbar { width:5px; }.dq-program-list::-webkit-scrollbar-thumb { background:rgba(255,255,255,.2); border-radius:5px; }
                .dq-program-main { grid-template-columns:42px minmax(0,1fr) auto; }
                .dq-program-mark { width:36px; height:36px; display:grid; place-items:center; border-radius:7px; background:rgba(255,255,255,.075); color:rgba(255,255,255,.72); font-size:.8rem; font-weight:720; }
                .dq-program-mark img { width:100%; height:100%; object-fit:contain; }
                .dq-program-row { background:transparent; border-color:rgba(255,255,255,.055); }
                .dq-program-row .dq-storage-value { color:rgba(255,255,255,.52); font-size:.8rem; }
                .dq-program-row.is-selected { background:rgba(255,255,255,.065); border-color:rgba(255,255,255,.12); }
                .dq-storage-program-manager { min-width:0; min-height:0; flex:1; display:grid; grid-template-columns:minmax(300px,1.18fr) minmax(250px,.82fr); gap:14px; }
                .dq-storage-program-detail { min-width:0; min-height:0; padding:18px; border:1px solid rgba(255,255,255,.085); border-radius:8px; background:rgba(255,255,255,.032); display:flex; flex-direction:column; align-items:flex-start; gap:13px; }
                .dq-storage-program-detail .dq-program-mark { width:62px; height:62px; border-radius:12px; font-size:1.1rem; }
                .dq-storage-program-detail h3 { margin:0; max-width:100%; font-size:clamp(1.08rem,1.35vw,1.45rem); font-weight:570; overflow:hidden; text-overflow:ellipsis; white-space:nowrap; }
                .dq-storage-program-detail p { margin:0; color:rgba(255,255,255,.52); font-size:.76rem; line-height:1.45; }
                .dq-storage-program-facts { width:100%; display:grid; margin-top:3px; border-top:1px solid rgba(255,255,255,.075); }
                .dq-storage-program-facts span { padding:9px 0; border-bottom:1px solid rgba(255,255,255,.075); color:rgba(255,255,255,.64); font-size:.72rem; overflow:hidden; text-overflow:ellipsis; white-space:nowrap; }
                .dq-storage-program-actions { width:100%; margin-top:auto; display:grid; grid-template-columns:1fr 1fr; gap:8px; }
                .dq-storage-program-actions .dq-program-action { min-width:0; padding:0 9px; font-size:.76rem; }
                .dq-content.dq-storage-page { height:100vh; max-height:100vh; min-height:0; overflow:hidden; }
                .dq-storage-page .dq-heading { flex:0 0 auto; }
                .dq-storage-page .dq-sub { flex:0 0 auto; max-width:880px; }
                .dq-storage-overview-console { width:min(100%,1680px); min-height:0; flex:1; display:grid; grid-template-columns:1fr; grid-template-rows:auto minmax(0,1fr); gap:12px; }
                .dq-storage-overview-console .dq-storage-capacity-panel { min-height:0; padding:clamp(16px,1.6vw,25px); display:grid; grid-template-columns:minmax(300px,.72fr) minmax(520px,1.28fr); grid-template-rows:auto auto auto auto; column-gap:clamp(28px,3vw,52px); row-gap:12px; align-items:center; }
                .dq-storage-drive-strip { grid-column:1 / -1; grid-row:1; min-width:0; display:grid; grid-template-columns:auto minmax(0,1fr) auto; align-items:center; gap:clamp(14px,1.5vw,24px); padding-bottom:12px; border-bottom:1px solid rgba(255,255,255,.08); }
                .dq-storage-drive-strip-title { display:grid; gap:4px; min-width:max-content; }
                .dq-storage-drive-strip-title span { color:rgba(255,255,255,.44); font-size:.68rem; font-weight:720; letter-spacing:.11em; text-transform:uppercase; }
                .dq-storage-drive-strip-title strong { font-size:1rem; font-weight:590; }
                .dq-storage-drive-strip .dq-drive-tabs { width:auto; }
                .dq-storage-drive-strip .dq-drive-tab { flex:0 0 max(240px,calc((100% - 20px)/3)); scroll-snap-align:start; }
                .dq-storage-drive-strip [data-action="refresh-storage"] { min-width:clamp(190px,15vw,250px); min-height:56px; padding-inline:18px; }
                .dq-storage-overview-console .dq-storage-capacity-main { grid-column:1; grid-row:2 / 4; }
                .dq-storage-overview-console .dq-storage-capacity-main strong { font-size:clamp(3.2rem,5vw,6rem); white-space:nowrap; }
                .dq-storage-overview-console .dq-storage-bar { grid-column:2; grid-row:2; align-self:end; }
                .dq-storage-overview-console .dq-storage-summary { grid-column:2; grid-row:3; }
                .dq-storage-overview-console .dq-storage-toolbar { grid-column:1 / -1; grid-row:4; width:100%; margin-top:0; padding-top:11px; }
                .dq-storage-overview-console .dq-storage-category-panel { min-height:0; }
                .dq-storage-console-list { min-height:0; display:flex; flex-direction:column; gap:7px; overflow-y:auto; scrollbar-width:none; }
                .dq-storage-console-list::-webkit-scrollbar { display:none; }
                .dq-storage-console-row { width:100%; min-height:68px; padding:9px 16px; border:1px solid transparent; border-radius:7px; background:transparent; color:#fff; display:grid; grid-template-columns:12px minmax(0,1fr) auto; align-items:center; gap:13px; text-align:left; font:inherit; outline:none; }
                .dq-storage-console-row:focus,.dq-storage-console-row.nav-focused-el { background:rgba(255,255,255,.11); border-color:rgba(255,255,255,.74); box-shadow:inset 3px 0 0 #fff; }
                .dq-storage-console-row .dq-storage-legend-dot { width:10px; height:10px; border-radius:50%; }
                .dq-storage-console-copy { min-width:0; display:grid; gap:4px; }
                .dq-storage-console-copy strong { font-size:1rem; font-weight:590; }
                .dq-storage-console-copy small { color:rgba(255,255,255,.43); font-size:.72rem; }
                .dq-storage-console-value { display:grid; justify-items:end; gap:3px; font-variant-numeric:tabular-nums; }
                .dq-storage-console-value strong { font-size:.98rem; font-weight:590; }
                .dq-storage-console-value small { color:rgba(255,255,255,.48); font-size:.68rem; font-weight:620; }
                .dq-storage-category-actions { flex:0 0 auto; padding-top:12px; border-top:1px solid rgba(255,255,255,.08); }
                .dq-storage-remove-programs { width:100%; min-height:58px; padding:0 16px; border:1px solid rgba(255,255,255,.13); border-radius:7px; background:rgba(255,255,255,.055); color:#fff; display:flex; align-items:center; justify-content:space-between; gap:18px; text-align:left; font:inherit; outline:none; }
                .dq-storage-remove-programs span { display:grid; gap:3px; }.dq-storage-remove-programs strong { font-size:.94rem; }.dq-storage-remove-programs small { color:rgba(255,255,255,.45); font-size:.7rem; }
                .dq-storage-remove-programs:focus,.dq-storage-remove-programs.nav-focused-el { background:#fff; color:#0b1020; border-color:#fff; }.dq-storage-remove-programs:focus small,.dq-storage-remove-programs.nav-focused-el small { color:rgba(11,16,32,.58); }
                .dq-storage-programs-toolbar { width:min(100%,1680px); display:flex; align-items:center; gap:10px; }
                .dq-storage-back { min-height:48px; padding:0 17px; border:1px solid rgba(255,255,255,.13); border-radius:7px; background:rgba(255,255,255,.05); color:#fff; font:inherit; outline:none; }
                .dq-storage-back:focus,.dq-storage-back.nav-focused-el { background:#fff; color:#0b1020; }
                .dq-storage-programs-toolbar .dq-drive-tabs { flex:1; width:auto; min-width:0; flex-wrap:nowrap; overflow-x:auto; scrollbar-width:none; }
                .dq-storage-programs-toolbar .dq-drive-tabs::-webkit-scrollbar { display:none; }
                .dq-storage-programs-layout { width:min(100%,1680px); min-height:0; flex:1; display:grid; grid-template-columns:minmax(520px,1.32fr) minmax(340px,.68fr); gap:clamp(18px,2vw,30px); }
                .dq-storage-programs-list-panel,.dq-storage-programs-layout .dq-storage-program-detail { min-height:0; border:1px solid rgba(255,255,255,.09); border-radius:10px; background:linear-gradient(145deg,rgba(255,255,255,.055),rgba(255,255,255,.014) 76%); }
                .dq-storage-programs-list-panel { padding:16px; display:flex; flex-direction:column; gap:11px; overflow:hidden; }
                .dq-storage-programs-list-head { display:flex; align-items:end; justify-content:space-between; gap:18px; }
                .dq-storage-programs-list-head h2 { margin:3px 0 0; font-size:1.25rem; font-weight:530; }
                .dq-storage-programs-list-head span:last-child { color:rgba(255,255,255,.48); font-size:.75rem; }
                .dq-storage-programs-list-panel .dq-program-list { min-height:0; flex:1; }
                .dq-storage-programs-layout .dq-storage-program-detail { padding:clamp(20px,2vw,30px); }
                .dq-storage-level-toolbar { width:min(100%,1680px); display:flex; align-items:center; gap:10px; flex:0 0 auto; }
                .dq-storage-level-toolbar .dq-drive-tabs { width:auto; min-width:0; flex:1; flex-wrap:nowrap; overflow-x:auto; scrollbar-width:none; }
                .dq-storage-level-toolbar .dq-drive-tabs::-webkit-scrollbar { display:none; }
                .dq-storage-category-detail-panel { width:min(100%,1680px); min-height:0; flex:1; padding:clamp(18px,2vw,28px); border:1px solid rgba(255,255,255,.09); border-radius:10px; background:linear-gradient(145deg,rgba(255,255,255,.055),rgba(255,255,255,.014) 76%); display:flex; flex-direction:column; gap:14px; overflow:hidden; }
                .dq-storage-category-detail-head { display:flex; align-items:end; justify-content:space-between; gap:24px; padding:0 2px 12px; border-bottom:1px solid rgba(255,255,255,.08); }
                .dq-storage-category-detail-head h2 { margin:4px 0 0; font-size:clamp(1.35rem,1.8vw,2rem); font-weight:520; }
                .dq-storage-category-detail-head>strong { font-size:clamp(1.4rem,2vw,2.25rem); font-weight:420; }
                .dq-storage-vertical-list { min-height:0; flex:1; overflow-y:auto; overscroll-behavior:contain; display:flex; flex-direction:column; gap:7px; padding:1px 7px 8px 1px; scrollbar-width:thin; scrollbar-color:rgba(255,255,255,.28) transparent; }
                .dq-storage-vertical-list::-webkit-scrollbar { width:5px; }.dq-storage-vertical-list::-webkit-scrollbar-thumb { background:rgba(255,255,255,.28); border-radius:5px; }
                .dq-storage-vertical-list[data-storage-detail-scroll]:focus { outline:none; }
                .dq-storage-programs-page .dq-storage-category-detail-panel { padding-right:clamp(18px,2vw,28px); }
                .dq-storage-programs-page .dq-program-list { width:100%; }
                .dq-storage-program-search { width:min(100%,420px); min-height:46px; flex:0 0 auto; box-sizing:border-box; padding:0 14px; border:1px solid rgba(255,255,255,.16); border-radius:7px; background:rgba(255,255,255,.05); color:#fff; color-scheme:dark; font:inherit; }
                .dq-storage-program-search:focus { outline:2px solid #fff; outline-offset:2px; }
                .dq-program-inline-detail { display:grid; grid-template-columns:minmax(0,1fr) auto; gap:12px 22px; padding:13px 14px 14px 64px; border-top:1px solid rgba(255,255,255,.08); background:rgba(255,255,255,.025); }
                .dq-program-inline-copy { min-width:0; display:grid; gap:7px; align-content:start; }
                .dq-program-inline-facts { display:flex; flex-wrap:wrap; gap:7px 18px; color:rgba(255,255,255,.55); font-size:.72rem; }
                .dq-program-inline-note { margin:0; color:rgba(255,255,255,.47); font-size:.7rem; line-height:1.45; }
                .dq-program-inline-detail .dq-storage-program-actions { width:auto; min-width:330px; margin:0; align-self:center; }
                .dq-program-inline-detail .dq-program-action { min-height:54px; padding:0 20px; font-size:.88rem; font-weight:680; transition:background-color .12s ease,color .12s ease,border-color .12s ease,transform .12s ease; }
                .dq-program-inline-detail .dq-program-action:focus { background:#fff; color:#0b1020; border-color:#fff; outline:3px solid rgba(255,255,255,.42); outline-offset:3px; box-shadow:0 12px 26px rgba(0,0,0,.3); transform:translateY(-2px); }
                .dq-program-inline-detail .dq-program-action.danger:focus { background:#fff; color:#0b1020; border-color:#fff; }
                .dq-program-inline-detail .dq-storage-program-status { grid-column:1 / -1; color:rgba(255,255,255,.7); font-size:.72rem; }
                .dq-storage-node-group { flex:0 0 auto; display:grid; gap:6px; padding:14px 16px; border:1px solid rgba(255,255,255,.065); border-radius:8px; background:rgba(255,255,255,.025); color:#fff; text-align:left; font:inherit; outline:none; }
                .dq-storage-node-group:focus,.dq-storage-node-group.nav-focused-el { background:rgba(255,255,255,.11); border-color:rgba(255,255,255,.78); box-shadow:inset 3px 0 0 #fff; }
                .dq-storage-node-group-head,.dq-storage-node-item { display:flex; align-items:center; justify-content:space-between; gap:20px; }
                .dq-storage-node-group-head strong { font-size:1rem; font-weight:600; }.dq-storage-node-group-head span { font-variant-numeric:tabular-nums; }
                .dq-storage-node-items { display:grid; gap:4px; padding-top:8px; border-top:1px solid rgba(255,255,255,.065); }
                .dq-storage-node-item { color:rgba(255,255,255,.56); font-size:.76rem; }
                .dq-storage-category-view .dq-storage-category-detail-head { padding-bottom:16px; }
                .dq-storage-category-view .dq-storage-category-detail-head h2 { font-size:clamp(1.55rem,1.75vw,2.25rem); }
                .dq-storage-category-view .dq-storage-category-detail-head>strong { font-size:clamp(1.55rem,1.8vw,2.35rem); }
                .dq-storage-category-view .dq-storage-node-group { gap:12px; padding:clamp(18px,1.4vw,26px) clamp(20px,1.7vw,32px); }
                .dq-storage-category-view .dq-storage-node-group-head strong { font-size:clamp(1.12rem,1.15vw,1.48rem); }
                .dq-storage-category-view .dq-storage-node-group-head>span { font-size:clamp(1.02rem,1.05vw,1.32rem); font-weight:620; }
                .dq-storage-category-view .dq-storage-node-items { gap:9px; padding-top:13px; }
                .dq-storage-category-view .dq-storage-node-item { min-height:34px; font-size:clamp(.96rem,.95vw,1.2rem); line-height:1.42; }
                .dq-storage-category-view .dq-storage-node-item strong { color:rgba(255,255,255,.82); font-size:inherit; }
                .dq-storage-loading-panel { width:min(100%,1680px); min-height:0; flex:1; border:1px solid rgba(255,255,255,.09); border-radius:10px; background:linear-gradient(145deg,rgba(255,255,255,.055),rgba(255,255,255,.014) 76%); display:grid; place-items:center; }
                .dq-storage-loading-state { display:grid; justify-items:center; gap:16px; color:rgba(255,255,255,.68); font-size:clamp(1rem,1.05vw,1.3rem); }
                .dq-storage-loading-ring { width:48px; height:48px; border:3px solid rgba(255,255,255,.16); border-top-color:rgba(255,255,255,.86); border-radius:50%; animation:dqSpin .8s linear infinite; }
                .dq-program-row .dq-program-main { min-height:70px; }
                .dq-storage-program-detail-page { width:min(100%,1120px); min-height:0; flex:1; padding:clamp(26px,3vw,48px); border:1px solid rgba(255,255,255,.09); border-radius:11px; background:linear-gradient(145deg,rgba(255,255,255,.065),rgba(255,255,255,.016) 76%); display:grid; grid-template-rows:auto auto minmax(0,1fr) auto; gap:clamp(18px,2.2vh,30px); overflow:hidden; }
                .dq-storage-program-hero { display:grid; grid-template-columns:clamp(92px,8vw,132px) minmax(0,1fr); align-items:center; gap:clamp(22px,2.4vw,38px); }
                .dq-storage-program-hero .dq-program-mark { width:100%; aspect-ratio:1; height:auto; border-radius:20px; font-size:2rem; }
                .dq-storage-program-hero-copy { min-width:0; display:grid; gap:7px; }.dq-storage-program-hero-copy h2 { margin:0; font-size:clamp(2rem,3.2vw,4rem); font-weight:380; overflow:hidden; text-overflow:ellipsis; white-space:nowrap; }.dq-storage-program-hero-copy p { margin:0; color:rgba(255,255,255,.55); }
                .dq-storage-program-detail-page .dq-storage-program-facts { grid-template-columns:repeat(3,minmax(0,1fr)); gap:0 24px; }
                .dq-storage-program-detail-page .dq-storage-program-facts span { font-size:.82rem; }
                .dq-storage-program-guidance { align-self:start; max-width:70ch; color:rgba(255,255,255,.55); font-size:.88rem; line-height:1.55; }
                .dq-storage-program-detail-page .dq-storage-program-actions { max-width:680px; justify-self:end; margin-top:0; }
                @media (min-width: 3000px) and (min-height: 1600px) {
                    .dq-content { padding:90px 120px; gap:24px; }
                    .dq-sub { max-width:900px; }
                    .dq-grid { grid-template-columns:repeat(3,minmax(320px,1fr)); gap:22px; max-width:1240px; }
                    .dq-card { min-height:224px; padding:28px; gap:28px; }
                    .dq-update-entry { min-height:92px; padding:14px 18px; gap:18px; }
                    .dq-action, .dq-power-list .dq-action { min-height:80px; padding:0 24px; font-size:1.2rem; }
                    .dq-panel, .dq-app-grid, .dq-gpu-guidance, .dq-windows-guidance { max-width:1100px; }
                    .dq-actions { max-width:920px; gap:16px; }
                    .dq-app-grid { grid-template-columns:repeat(auto-fit,minmax(280px,1fr)); gap:18px; }
                    .dq-app-card { min-height:288px; padding:22px; }
                    .dq-app-art { min-height:156px; }
                    .dq-tab { min-width:165px; min-height:52px; }
                }
                @media (max-width: 900px) {
                    .doorpi-quick-panel { --dq-sidebar-width:320px; }
                    .dq-content { padding-inline:26px; }
                    .dq-grid, .dq-actions { grid-template-columns:1fr; }
                    .dq-storage-summary { grid-template-columns:repeat(2,minmax(0,1fr)); }
                    .dq-storage-console { grid-template-columns:1fr; }
                    .dq-storage-unified { grid-template-columns:1fr; min-height:0; overflow:visible; }
                    .dq-storage-program-manager { grid-template-columns:minmax(300px,1.15fr) minmax(250px,.85fr); min-height:520px; }
                    .dq-storage-overview-console,.dq-storage-programs-layout { grid-template-columns:1fr; }
                    .dq-storage-overview-console .dq-storage-capacity-panel { grid-template-columns:1fr; grid-template-rows:auto auto auto auto auto; }
                    .dq-storage-drive-strip { grid-column:1; grid-row:1; grid-template-columns:1fr auto; }
                    .dq-storage-drive-strip-title { grid-column:1 / -1; }
                    .dq-storage-overview-console .dq-storage-capacity-main { grid-column:1; grid-row:2; }
                    .dq-storage-overview-console .dq-storage-bar { grid-column:1; grid-row:3; }
                    .dq-storage-overview-console .dq-storage-summary { grid-column:1; grid-row:4; }
                    .dq-storage-overview-console .dq-storage-toolbar { grid-column:1; grid-row:5; }
                    .dq-program-inline-detail { grid-template-columns:1fr; padding-left:14px; }
                    .dq-program-inline-detail .dq-storage-program-actions { width:100%; min-width:0; }
                    .dq-actions.windows-update-actions { grid-template-areas: none; }
                    .dq-action.verify, .dq-action.manual, .dq-action.install, .dq-action.restart { grid-area: auto; }
                }
                @media (max-width: 1366px), (max-height: 780px) {
                    .dq-content { padding:28px; gap:12px; }
                    .dq-grid { grid-template-columns:repeat(auto-fit,minmax(180px,1fr)); gap:10px; }
                    .dq-card { min-height:132px; padding:16px; gap:14px; }
                    .dq-update-entry { min-height:62px; padding:8px 12px; gap:12px; }
                    .dq-panel { padding:14px; }
                    .dq-actions { grid-template-columns:repeat(2,minmax(170px,1fr)); gap:10px; }
                    .dq-action, .dq-power-list .dq-action { min-height:50px; font-size:.9rem; }
                    .dq-app-grid { grid-template-columns:repeat(auto-fit,minmax(180px,1fr)); gap:10px; }
                    .dq-app-card { min-height:198px; padding:12px; gap:12px; }
                    .dq-app-art { min-height:96px; }
                }
                @media (prefers-reduced-motion: reduce) {
                    .dq-sidebar, .dq-content { animation:none; }
                    .dq-menu-btn, .dq-card, .dq-action { transition:none; }
                }

/* Use the same quiet surfaces for system tasks; reserve contrast for navigation. */
.doorpi-quick-panel .dq-power-list { gap:0; max-width:min(36rem,100%); }
.doorpi-quick-panel .dq-power-list .dq-action {
    justify-content:flex-start; min-height:clamp(44px,5.4vh,78px); border:0; border-radius:2px;
    background:transparent; color:var(--doorpi-shell-ink); box-shadow:none;
}
.doorpi-quick-panel .dq-power-list .dq-action:nth-child(4) { margin-top:1rem; border-top:1px solid var(--doorpi-shell-edge); }
.doorpi-quick-panel .dq-power-list .dq-action-ico { color:var(--doorpi-shell-muted); background:transparent; }
.doorpi-quick-panel :is(.dq-storage-capacity-panel,.dq-storage-category-panel,.dq-storage-category-detail-panel,.sound-panel,.bt-detail-hero) {
    border:0; border-radius:4px; background:rgba(255,255,255,.035); box-shadow:none; backdrop-filter:none;
}
.doorpi-quick-panel .dq-storage-overview-console .dq-storage-capacity-main strong { font-size:clamp(2.1rem,3.3vw,4rem); font-weight:450; }
.doorpi-quick-panel .dq-storage-console-list,.doorpi-quick-panel .bt-device-list { gap:2px; }
.doorpi-quick-panel :is(.dq-storage-console-row,.bt-device-card,.sound-system-item) {
    border:0; border-bottom:1px solid var(--doorpi-shell-edge); border-radius:2px;
    background:transparent; box-shadow:none;
}
.doorpi-quick-panel :is(.bt-device-icon,.sound-device-icon) { background:transparent; color:var(--doorpi-shell-muted); }
.doorpi-quick-panel :is(.dq-power-list .dq-action,.dq-storage-console-row,.bt-device-card):is(:focus-visible,.nav-focused-el) {
    background:var(--doorpi-shell-ink); color:#171b25; outline:2px solid var(--doorpi-shell-focus); outline-offset:-2px;
}
.doorpi-quick-panel :is(.dq-power-list .dq-action,.dq-storage-console-row,.bt-device-card):is(:focus-visible,.nav-focused-el) :is(span,strong,small,svg) { color:inherit; }

/* Update sources share one navigation strip; the current task precedes its details. */
.dq-updates-page .dq-heading { font-size:clamp(1.65rem,2.4vw,3rem); }
.dq-updates-page > :is(.dq-update-tabs,.dq-panel,.dq-list,.dq-actions,.dq-release-notes,.dq-app-grid) { width:min(100%,64rem); }
.dq-updates-page .dq-update-tabs { gap:clamp(14px,2vw,36px); margin:0; }
.dq-updates-page .dq-tab { padding-inline:.4rem; }
.dq-updates-page .dq-panel { border:0; background:none; padding:0; }
.dq-updates-page .dq-meta { padding:0; margin:0; gap:1em; }
.dq-updates-page .dq-sub { margin:0; color:var(--doorpi-shell-ink); }
.dq-updates-page .dq-actions { display:flex; flex-wrap:wrap; gap:8px; }
.dq-updates-page .dq-action { min-height:2.9em; min-width:0; width:auto; border-radius:3px; }
.dq-updates-page [hidden] { display:none !important; }
.dq-updates-page .dq-release-notes { max-height:36vh; min-height:5rem; flex-shrink:0; overflow:auto; margin:0; padding:0 1.2rem 1rem; border:0; border-radius:3px; background:rgba(255,255,255,.04); }
.dq-updates-page .dq-release-notes:focus { outline:2px solid var(--doorpi-shell-focus); outline-offset:-2px; }
.dq-updates-page .dq-release-head { background:none; color:var(--doorpi-shell-muted); }
.dq-updates-page .dq-release-entry ul { max-width:74ch; color:var(--doorpi-shell-ink); }
.dq-update-section-title { font-size:1.1rem; margin:0; font-weight:600; }

/* The update directory is a single controller lane; each source opens its own page. */
.dq-update-index .dq-update-directory { width:min(100%,76rem); gap:0; }
.dq-update-index .dq-update-entry { grid-template-columns:minmax(0,1fr) auto 1rem; align-items:center; justify-items:start; width:100%; padding:1.15rem 1rem; border:0; border-bottom:1px solid var(--doorpi-shell-edge); border-radius:2px; text-align:left; box-shadow:none; background:transparent; }
.dq-update-index .dq-update-entry:is(:focus,.nav-focused-el) { transform:none; outline:2px solid var(--doorpi-shell-focus); outline-offset:-2px; background:var(--doorpi-shell-focus-fill); }
.dq-update-heading { display:grid; justify-items:start; gap:.8rem; }
.dq-update-back { font:inherit; color:var(--doorpi-shell-muted); background:none; border:0; padding:.35rem .5rem; }
.dq-update-back:focus { outline:2px solid var(--doorpi-shell-focus); }
.dq-updates-page > :is(.dq-release-notes,.dq-list,.dq-panel,.dq-actions) { width:min(100%,76rem); }
.dq-updates-page .dq-app-grid { display:grid; width:min(100%,76rem); grid-template-columns:repeat(auto-fit,minmax(min(100%,28rem),1fr)); gap:clamp(14px,1.4vw,22px); }
.dq-updates-page .dq-app-card { display:grid; grid-template-rows:auto 1fr; padding:0; gap:0; min-height:0; border-radius:7px; overflow:hidden; }
.dq-updates-page .dq-app-art { width:100%; height:auto; min-height:0; aspect-ratio:16/9; border-radius:0; box-shadow:none; }
.dq-updates-page .dq-app-art img { width:min(46%,220px); height:min(64%,220px); object-fit:contain; }
.dq-updates-page .dq-app-cover { transform:none; filter:none; background-size:contain; }
.dq-updates-page .dq-app-copy { padding:1rem clamp(16px,1.4vw,24px) 1.1rem; }
.dq-updates-page .dq-app-add { grid-column:1 / -1; grid-template-columns:88px minmax(0,1fr); grid-template-rows:1fr; align-items:center; min-height:0; padding:12px 16px; }
.dq-updates-page .dq-app-add .dq-app-art { width:88px; aspect-ratio:1; min-height:0; border-radius:6px; }
.dq-updates-page .dq-app-add .dq-app-copy { padding:0 clamp(8px,1vw,16px); }
`;
            document.head.appendChild(s);
        }

        function esc(value) {
            return typeof escapeHtml === 'function'
                ? escapeHtml(String(value ?? ''))
                : String(value ?? '').replace(/[&<>"']/g, ch => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[ch]));
        }

        function canOpen() {
            return window.isDoorpiStableHomeState?.() === true &&
                window.isDoorpiFileBrowserOpen?.() !== true;
        }

        function ensure() {
            ensureStyles();
            let overlay = document.getElementById('doorpiQuickPanel');
            if (overlay) return overlay;
            overlay = document.createElement('div');
            overlay.id = 'doorpiQuickPanel';
            overlay.className = 'doorpi-quick-panel doorpi-manager-overlay';
            overlay.dataset.required = 'false';
            overlay.addEventListener('click', (e) => {
                if (e.target !== overlay) return;
                if (storageUninstallerIsActive(selectedStorageProgramId)) {
                    e.preventDefault();
                    e.stopPropagation();
                    requestAnimationFrame(() => api.focusStorageUninstallerReturn(selectedStorageProgramId));
                    return;
                }
                close();
            });
            document.body.appendChild(overlay);
            return overlay;
        }

        function statusPill(kind, status) {
            if (['error','access-denied'].includes(status?.status)) return `<span class="dq-pill err">${t('quickError')}</span>`;
            const phase = { checking:'quickChecking', downloading:'windowsUpdateDownloading', installing:'windowsUpdateInstalling' }[status?.status];
            if (phase) return `<span class="dq-pill">${t(phase)}</span>`;
            if (kind === 'gpu') {
                const adapters = Array.isArray(status?.adapters) ? status.adapters : [];
                const updaters = Array.isArray(status?.updaters) ? status.updaters : [];
                if (status?.status === 'error') return `<span class="dq-pill err">${t('quickError')}</span>`;
                if (!status?.lastCheckedAt && !adapters.length) return `<span class="dq-pill">${t('updateUnchecked')}</span>`;
                if (!adapters.length) return `<span class="dq-pill warn">${t('quickNoGpu')}</span>`;
                if (!updaters.length) return `<span class="dq-pill warn">${t('quickNoApp')}</span>`;
                return `<span class="dq-pill">${t('quickDetected')}</span>`;
            }
            if (kind === 'doorpi') {
                const available = !!(status?.doorpiUpdateAvailable || status?.updaterUpdateAvailable);
                if (status?.forceUpdate) return `<span class="dq-pill warn">${t('updateRequired')}</span>`;
                if (status?.status === 'not-configured') return `<span class="dq-pill warn">${t('updateSetupNeeded')}</span>`;
                if (available) return `<span class="dq-pill warn">${t('quickAvailable')}</span>`;
                if (status?.status === 'error') return `<span class="dq-pill err">${t('quickError')}</span>`;
                if (status?.status === 'checking') return `<span class="dq-pill">${t('quickChecking')}</span>`;
                return `<span class="dq-pill">${t(status?.lastCheckedAt ? 'quickUpdated' : 'updateUnchecked')}</span>`;
            }
            const updates = Array.isArray(status?.updates) ? status.updates : [];
            if (status?.rebootRequired) return `<span class="dq-pill warn">${t('quickRestart')}</span>`;
            if (status?.status === 'error') return `<span class="dq-pill err">${t('quickError')}</span>`;
            if (status?.status === 'checking' || status?.status === 'downloading' || status?.status === 'installing') return `<span class="dq-pill">${t('quickProcessing')}</span>`;
            if (updates.length) return `<span class="dq-pill warn">${t('quickAvailable')}</span>`;
            return `<span class="dq-pill">${t(status?.lastCheckedAt ? 'quickUpdated' : 'updateUnchecked')}</span>`;
        }

        function dateText(value) {
            if (!value) return t('never');
            const d = new Date(value);
            if (Number.isNaN(d.getTime())) return t('never');
            return d.toLocaleDateString(undefined, { day: '2-digit', month: '2-digit' }) + ' ' +
                d.toLocaleTimeString(undefined, { hour: '2-digit', minute: '2-digit' });
        }

        function sizeText(bytes) {
            const value = Number(bytes || 0);
            if (!Number.isFinite(value) || value <= 0) return '';
            if (value >= 1024 * 1024 * 1024) return `${(value / (1024 * 1024 * 1024)).toFixed(1)} GB`;
            if (value >= 1024 * 1024) return `${(value / (1024 * 1024)).toFixed(0)} MB`;
            return `${Math.max(1, Math.round(value / 1024))} KB`;
        }

        function windowsActionLabel(status) {
            if (status === 'installing') return t('windowsUpdateInstalling');
            if (status === 'downloading') return t('windowsUpdateDownloading');
            if (status === 'checking') return t('windowsUpdateChecking');
            return t('checkWindows');
        }

        function windowsPackageState(item) {
            if (item?.rebootRequired || item?.status === 'reboot-required')
                return { text: t('windowsUpdateRebootPending'), cls: 'restart' };
            const keys = {
                pending: 'windowsUpdatePending',
                downloading: 'windowsUpdateDownloading',
                downloaded: 'windowsUpdateDownloaded',
                installing: 'windowsUpdateInstalling',
                installed: 'windowsUpdateInstalled',
                error: 'windowsUpdatePackageError'
            };
            return { text: t(keys[item?.status] || 'windowsUpdatePending'), cls: '' };
        }

        function windowsUpdateRows(status, updates) {
            const progress = Array.isArray(status?.packageProgress) ? status.packageProgress : [];
            if (!progress.length) {
                return updates.length
                    ? updates.map(update => `<div class="dq-update-row"><span>${esc(update.title || t('quickWindowsUpdateName'))}</span><span>${esc(sizeText(update.sizeBytes))}</span></div>`).join('')
                    : `<div class="dq-update-row"><span>${t('windowsUpdateNoneListed')}</span></div>`;
            }

            const updatesById = new Map(updates.map(update => [String(update.updateId || '').toLowerCase(), update]));
            return progress.map(item => {
                const update = updatesById.get(String(item.updateId || '').toLowerCase());
                const state = windowsPackageState(item);
                const percent = Math.max(0, Math.min(100, Number(item.percent) || 0));
                const detail = [state.text, `${Math.round(percent)}%`, sizeText(update?.sizeBytes)].filter(Boolean).join(' - ');
                return `<div class="dq-update-progress">
                    <div class="dq-update-progress-head"><span class="dq-update-progress-title">${esc(item.title || update?.title || t('quickWindowsUpdateName'))}</span><span class="dq-update-progress-state ${state.cls}">${esc(detail)}</span></div>
                    <div class="dq-progress-track"><div class="dq-progress-fill" style="--progress:${percent}%"></div></div>
                </div>`;
            }).join('');
        }

        function iconSvg(id, cls = '') {
            const icons = {
                updates: '<path d="M21 12a9 9 0 0 1-15.5 6.2"/><path d="M3 12A9 9 0 0 1 18.5 5.8"/><path d="M18.5 2.8v3h-3"/><path d="M5.5 21.2v-3h3"/>',
                connectivity: '<path d="M12 2v20l6-6-6-4 6-4-6-6Z"/><path d="M6.5 6.5 12 12l-5.5 5.5"/>',
                sound: '<path d="M4 9v6h4l5 4V5L8 9H4Z"/><path d="M16.5 8.5a5 5 0 0 1 0 7"/><path d="M19 6a8.5 8.5 0 0 1 0 12"/>',
                storage: '<ellipse cx="12" cy="5" rx="8" ry="3"/><path d="M4 5v7c0 1.7 3.6 3 8 3s8-1.3 8-3V5"/><path d="M4 12v7c0 1.7 3.6 3 8 3s8-1.3 8-3v-7"/>',
                files: '<path d="M3 7h6l2 2h10v9a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V7Z"/><path d="M3 11h18"/>',
                users: '<path d="M16 21v-2a4 4 0 0 0-4-4H7a4 4 0 0 0-4 4v2"/><circle cx="9.5" cy="7" r="4"/><path d="M22 21v-2a4 4 0 0 0-3-3.85"/><path d="M16 3.15a4 4 0 0 1 0 7.7"/>',
                power: '<path d="M12 2v10"/><path d="M18.4 6.6a9 9 0 1 1-12.8 0"/>',
                settings: '<path d="M12.22 2h-.44a2 2 0 0 0-2 2v.18a2 2 0 0 1-1 1.73l-.43.25a2 2 0 0 1-2 0l-.15-.08a2 2 0 0 0-2.73.73l-.22.38a2 2 0 0 0 .73 2.73l.15.1a2 2 0 0 1 1 1.72v.51a2 2 0 0 1-1 1.74l-.15.09a2 2 0 0 0-.73 2.73l.22.38a2 2 0 0 0 2.73.73l.15-.08a2 2 0 0 1 2 0l.43.25a2 2 0 0 1 1 1.73V20a2 2 0 0 0 2 2h.44a2 2 0 0 0 2-2v-.18a2 2 0 0 1 1-1.73l.43-.25a2 2 0 0 1 2 0l.15.08a2 2 0 0 0 2.73-.73l.22-.38a2 2 0 0 0-.73-2.73l-.15-.09a2 2 0 0 1-1-1.74v-.51a2 2 0 0 1 1-1.72l.15-.1a2 2 0 0 0 .73-2.73l-.22-.38a2 2 0 0 0-2.73-.73l-.15.08a2 2 0 0 1-2 0l-.43-.25a2 2 0 0 1-1-1.73V4a2 2 0 0 0-2-2Z"/><circle cx="12" cy="12" r="3"/>',
                arrowRight: '<path d="M5 12h14"/><path d="m13 6 6 6-6 6"/>',
                refresh: '<path d="M21 12a9 9 0 0 1-15.5 6.2"/><path d="M3 12A9 9 0 0 1 18.5 5.8"/><path d="M18.5 2.8v3h-3"/>',
                external: '<path d="M15 3h6v6"/><path d="M10 14 21 3"/><path d="M21 14v5a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h5"/>',
                sleep: '<path d="M20.5 14.5A8.5 8.5 0 1 1 9.5 3.5 7 7 0 0 0 20.5 14.5Z"/>',
                shutdown: '<path d="M12 2v10"/><path d="M18.4 6.6a9 9 0 1 1-12.8 0"/>',
                close: '<path d="M18 6 6 18"/><path d="m6 6 12 12"/>',
                desktop: '<rect x="2" y="3" width="20" height="14" rx="2" ry="2"/><line x1="8" y1="21" x2="16" y2="21"/><line x1="12" y1="17" x2="12" y2="21"/>'
            };
            return `<svg class="${cls}" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">${icons[id] || icons.arrowRight}</svg>`;
        }

        function hasPendingQuickUpdates() {
            const hasDoorpiUpdate = !!(doorpiStatus?.doorpiUpdateAvailable || doorpiStatus?.updaterUpdateAvailable);
            const hasWindowsUpdate = !!windowsStatus?.rebootRequired || ((windowsStatus?.updates || []).length > 0);
            return hasDoorpiUpdate || hasWindowsUpdate;
        }

        function sidebar() {
            const updateDot = `<span class="dq-dot" aria-hidden="true" ${hasPendingQuickUpdates() ? '' : 'hidden'}></span>`;
            const groups = [
                ['quickSystem', [
                    ['sound', 'soundTitle'],
                    ['connectivity', 'navSetConnectivity'],
                    ['controls', 'controlsSettingsTitle'],
                    ['storage', 'quickStorageLabel'],
                    ['updates', 'updatesTitle'],
                    ['settings', 'quickGeneralSettings']
                ]],
                ['quickContentGroup', [
                    ['screenshots', 'screenshotGalleryTitle'],
                    ['files', 'fileExplorerTitle']
                ]],
                ['quickDoorpiGroup', [
                    ['personalization', 'personalizationTitle']
                ]]
            ];
            const row = ([id, label]) => `
                <button class="dq-menu-btn ${section === id ? 'active' : ''}" data-section="${id}" tabindex="0">
                    <span class="dq-menu-label">${t(label)}</span>
                    <span class="dq-menu-trailing" aria-hidden="true">
                        ${id === 'updates' ? updateDot : ''}
                        <span class="dq-menu-open"><span class="gp-face-btn gp-a">A</span><span>${t('quickOpen')}</span></span>
                    </span>
                </button>`;
            return `
                <aside class="dq-sidebar">
                    <header class="dq-brand"><h2 class="dq-title">${t('quickPanel')}</h2></header>
                    ${groups.map(([title, entries]) => `
                        <section class="dq-menu" aria-labelledby="dq-group-${title}">
                            <h3 class="dq-menu-group-title" id="dq-group-${title}">${t(title)}</h3>
                            ${entries.map(row).join('')}
                        </section>`).join('')}
                    <div class="dq-menu dq-sidebar-bottom">
                        ${row(['power', 'quickPower'])}
                    </div>
                </aside>
            `;
        }

        function powerContent() {
            return `
                <section class="dq-content">
                    <h1 class="dq-heading">${t('quickPower', 'Energia')}</h1>
                    <div class="dq-power-list">
                        <button class="dq-action" data-action="open-users" tabindex="0">
                            <span class="dq-action-ico">${iconSvg('users')}</span>
                            <span class="dq-action-label">${t('navChangeUser', 'Trocar Usuário')}</span>
                        </button>
                        <button class="dq-action" data-action="enter-desktop" tabindex="0">
                            <span class="dq-action-ico">${iconSvg('desktop')}</span>
                            <span class="dq-action-label">${t('sysActionDesktopTitle', 'Acessar Área de Trabalho')}</span>
                        </button>
                        <button class="dq-action" data-action="exit" tabindex="0">
                            <span class="dq-action-ico">${iconSvg('close')}</span>
                            <span class="dq-action-label">${t('quickExitDoorpi', 'Sair do Doorpi')}</span>
                        </button>
                        <button class="dq-action" data-action="suspend" tabindex="0">
                            <span class="dq-action-ico">${iconSvg('sleep')}</span>
                            <span class="dq-action-label">${t('powerSuspend', 'Suspender Sistema')}</span>
                        </button>
                        <button class="dq-action" data-action="restart" tabindex="0">
                            <span class="dq-action-ico">${iconSvg('refresh')}</span>
                            <span class="dq-action-label">${t('powerRestart', 'Reiniciar Sistema')}</span>
                        </button>
                        <button class="dq-action danger" data-action="shutdown" tabindex="0">
                            <span class="dq-action-ico">${iconSvg('shutdown')}</span>
                            <span class="dq-action-label">${t('powerShutdown', 'Desligar Sistema')}</span>
                        </button>
                    </div>
                </section>
            `;
        }

        function bluetoothContent() {
            return `
                <section class="dq-content">
                    <h1 class="dq-heading">Bluetooth</h1>
                    ${window.DoorpiBluetoothUI?.render?.('quick') || ''}
                </section>
            `;
        }

        function wifiContent() {
            return `
                <section class="dq-content">
                    <div class="dq-kicker">${t('connectivityQuickKicker')}</div>
                    <h1 class="dq-heading">Wi-Fi</h1>
                    <p class="dq-sub">${t('wifiQuickDesc')}</p>
                    ${window.DoorpiWifiUI?.render?.('quick') || ''}
                </section>
            `;
        }

        function soundContent() {
            return `
                <section class="dq-content">
                    <div class="dq-kicker">${t('quickPanel')}</div>
                    <h1 class="dq-heading">${t('soundTitle')}</h1>
                    ${window.DoorpiSoundUI?.render?.('quick') || ''}
                </section>
            `;
        }

        function connectivityHub() {
            return `
                <section class="dq-content">
                    <div class="dq-kicker">${t('quickPanel')}</div>
                    <h1 class="dq-heading">${t('navSetConnectivity')}</h1>
                    <p class="dq-sub">${t('quickConnectivityDesc')}</p>
                    <div class="dq-grid connectivity-grid">
                        <button class="dq-card" data-connectivity-view="bluetooth" tabindex="0"><div><h3>Bluetooth</h3><p>${t('bluetoothSettingsDesc')}</p></div></button>
                    </div>
                </section>`;
        }

        function updatesHub() {
            return `
                <section class="dq-content dq-update-index">
                    <h1 class="dq-heading">${t('updatesTitle')}</h1>
                    <div class="dq-update-directory">
                        <button class="dq-card dq-update-entry" data-update-view="doorpi" tabindex="0">
                            <div><h3>Doorpi</h3><p>${esc(doorpiStatus?.localDoorpiVersion || t('quickDoorpiDesc'))}</p></div>
                            ${statusPill('doorpi', doorpiStatus)}
                        </button>
                        <button class="dq-card dq-update-entry" data-update-view="windows" tabindex="0">
                            <div><h3>Windows</h3><p>${windowsStatus?.lastCheckedAt ? esc(t('windowsUpdateLastCheck', dateText(windowsStatus.lastCheckedAt))) : esc(t('quickWindowsDesc'))}</p></div>
                            ${statusPill('windows', windowsStatus)}
                        </button>
                        <button class="dq-card dq-update-entry" data-update-view="gpu" tabindex="0">
                            <div><h3>${t('videoCardTitle')}</h3><p>${esc((gpuStatus?.adapters || []).map(adapter => readGpuProp(adapter, 'name')).filter(Boolean).join(' · ') || t('quickGpuDesc'))}</p></div>
                            ${statusPill('gpu', gpuStatus)}
                        </button>
                    </div>
                </section>
            `;
        }

        function updateDetailHeading(label) {
            return `<header class="dq-update-heading"><button class="dq-update-back" data-update-view="hub" tabindex="0">‹ ${t('updatesTitle')}</button>
                <h1 class="dq-heading">${esc(label)}</h1></header>`;
        }

        function doorpiReleaseNotes(status) {
            const entries = Array.isArray(status?.changelog) ? status.changelog : [];
            const markup = entries
                .filter(entry => entry && (entry.title || entry.version || (entry.items || []).length))
                .map(entry => {
                    const items = Array.isArray(entry.items) ? entry.items : [];
                    return `<article class="dq-release-entry">
                        <div class="dq-release-title"><span>${esc(entry.title || 'Doorpi')}</span>${entry.version ? `<span class="dq-release-version">${esc(entry.version)}</span>` : ''}</div>
                        ${items.length ? `<ul>${items.map(item => `<li>${esc(item)}</li>`).join('')}</ul>` : ''}
                    </article>`;
                }).join('');
            return `<div class="dq-release-notes" role="region" aria-label="${esc(t('sysUpdateReleaseNotes'))}" ${markup ? 'tabindex="0"' : ''}>
                <div class="dq-release-head">${t('sysUpdateReleaseNotes')}</div>
                ${markup || `<div class="dq-release-entry"><span>${t('quickNoReleaseNotes')}</span></div>`}
            </div>`;
        }

        function doorpiDetail() {
            const s = doorpiStatus || {};
            const hasUpdate = !!(s.doorpiUpdateAvailable || s.updaterUpdateAvailable);
            const active = s.status === 'checking' || s.status === 'downloading' || s.status === 'installing';
            return `
                <section class="dq-content dq-updates-page dq-doorpi-updates">
                    ${updateDetailHeading('Doorpi')}

                    <p class="dq-sub">${esc(s.message || t('sysUpdateIdle'))}</p>
                    <div class="dq-panel">
                        <div class="dq-meta">
                            <span>Doorpi ${esc(s.localDoorpiVersion || '--')}${s.doorpiUpdateAvailable && s.remoteDoorpiVersion ? ' → ' + esc(s.remoteDoorpiVersion) : ''}</span>
                            ${s.updaterUpdateAvailable ? '<span>Updater '+esc(s.localUpdaterVersion || '—')+' → '+esc(s.remoteUpdaterVersion || '—')+'</span>' : ''}
                            <span>${t('windowsUpdateLastCheck', dateText(s.lastCheckedAt))}</span>
                        </div>
                    </div>
                    <div class="dq-actions">
                        <button class="dq-action" data-action="check-doorpi" tabindex="0" ${active ? 'data-busy="true"' : ''}><span class="dq-action-label">${active ? t({ checking:'quickChecking', downloading:'windowsUpdateDownloading', installing:'windowsUpdateInstalling' }[s.status]) : t('checkDoorpi')}</span><span class="dq-action-ico">${iconSvg('refresh', active ? 'dq-spin' : '')}</span></button>
                        <button class="dq-action primary" data-action="install-doorpi" tabindex="0" ${hasUpdate && !active ? '' : 'hidden disabled'}><span class="dq-action-label">${t('updateDoorpi')}</span><span class="dq-action-ico">${iconSvg('arrowRight')}</span></button>
                    </div>
                    ${doorpiReleaseNotes(s)}
                </section>
            `;
        }

        function windowsDetail() {
            const s = windowsStatus || {};
            const updates = Array.isArray(s.updates) ? s.updates : [];
            const packageProgress = Array.isArray(s.packageProgress) ? s.packageProgress : [];
            const active = s.status === 'checking' || s.status === 'downloading' || s.status === 'installing';
            return `
                <section class="dq-content dq-updates-page">
                    ${updateDetailHeading('Windows')}

                    <p class="dq-sub">${esc(s.message || t('windowsUpdateIdle'))}</p>
                    <div class="dq-panel">
                        <div class="dq-meta">
                            <span>${t('windowsUpdatePackages', packageProgress.length || updates.length)}</span>
                            ${active ? `<span>${t('windowsUpdateOverall', Math.max(0, Math.min(100, Number(s.overallPercent) || 0)))}</span>` : ''}
                            <span>${t('windowsUpdateLastCheck', dateText(s.lastCheckedAt))}</span>
                        </div>

                    </div>
                    <div class="dq-windows-guidance" ${updates.length && !s.rebootRequired ? '' : 'hidden'}>
                        <p><strong>${esc(t('windowsUpdateAdminNoticeTitle'))}</strong> ${esc(t('windowsUpdateAdminNoticeText'))}</p>
                    </div>
                    <div class="dq-actions windows-update-actions">
                        <button class="dq-action verify" data-action="check-windows" tabindex="0" ${active ? 'data-busy="true"' : ''}><span class="dq-action-label">${esc(windowsActionLabel(s.status))}</span><span class="dq-action-ico">${iconSvg('refresh', active ? 'dq-spin' : '')}</span></button>
                        <button class="dq-action manual" data-action="open-windows-update" tabindex="0"><span class="dq-action-label">${t('quickOpenWindowsUpdate')}</span><span class="dq-action-ico">${iconSvg('external')}</span></button>
                        <button class="dq-action primary install" data-action="install-windows" tabindex="0" ${(updates.length && !s.rebootRequired && !active) ? '' : 'hidden disabled'}><span class="dq-action-label">${t('windowsUpdateInstall')}</span><span class="dq-action-ico">${iconSvg('arrowRight')}</span></button>
                        <button class="dq-action primary restart" data-action="restart" tabindex="0" ${s.rebootRequired ? '' : 'disabled'}><span class="dq-action-label">${t('restartNow')}</span><span class="dq-action-ico">${iconSvg('shutdown')}</span></button>
                    </div>
                    <div class="dq-list">${windowsUpdateRows(s, updates)}</div>
                </section>
            `;
        }

        function vendorName(vendor) {
            const v = String(vendor || '').toLowerCase();
            if (v === 'nvidia') return 'NVIDIA';
            if (v === 'amd') return 'AMD';
            if (v === 'intel') return 'Intel';
            return vendor || 'GPU';
        }

        function updaterInitials(app) {
            const base = vendorName(readGpuProp(app, 'vendor')) || readGpuProp(app, 'name') || 'APP';
            return String(base).replace(/[^a-z0-9]/gi, '').slice(0, 3).toUpperCase() || 'APP';
        }

        function readGpuProp(obj, key) {
            if (!obj) return '';
            const pascal = key.charAt(0).toUpperCase() + key.slice(1);
            return obj[key] ?? obj[pascal] ?? '';
        }

        function gpuDetail() {
            const s = gpuStatus || {};
            const adapters = Array.isArray(s.adapters) ? s.adapters : [];
            const updaters = Array.isArray(s.updaters) ? s.updaters : [];
            return `
                <section class="dq-content dq-updates-page">
                    ${updateDetailHeading(t('videoCardTitle'))}

                    <p class="dq-sub">${esc(s.message || t('quickGpuIdle'))}</p>
                    <div class="dq-panel">
                        <div class="dq-meta">
                            <span>${t('quickLastReading', dateText(s.lastCheckedAt))}</span>
                        </div>
                        <div class="dq-list">
                            ${adapters.length ? adapters.map(adapter => `
                                <div class="dq-update-row">
                                    <span>${esc(readGpuProp(adapter, 'name') || vendorName(readGpuProp(adapter, 'vendor')))}</span>
                                    <span>${esc([vendorName(readGpuProp(adapter, 'vendor')), readGpuProp(adapter, 'driverVersion') || '--'].filter(Boolean).join(' - '))}</span>
                                </div>
                            `).join('') : `<div class="dq-update-row"><span>${t('quickNoVideoDriver')}</span></div>`}
                        </div>
                    </div>
                    <h2 class="dq-update-section-title">${t('updateDriverTools')}</h2>
                    <div class="dq-app-grid">
                        ${updaters.map(app => {
                            const id = readGpuProp(app, 'id');
                            const name = readGpuProp(app, 'name') || t('quickUpdater');
                            const vendor = readGpuProp(app, 'vendor');
                            const source = readGpuProp(app, 'source');
                            const imageUrl = readGpuProp(app, 'imageUrl');
                            const iconDataUrl = readGpuProp(app, 'iconDataUrl');
                            return `
                            <div class="dq-app-card" data-action="open-gpu-updater" data-updater-id="${esc(id)}" data-gpu-updater-card="true" tabindex="0" role="button">
                                <div class="dq-app-art">
                                    ${imageUrl ? `<div class="dq-app-cover" style="background-image:url('${esc(imageUrl)}')"></div>` : (iconDataUrl ? `<img src="${esc(iconDataUrl)}" alt="">` : `<div class="dq-app-fallback">${esc(updaterInitials(app))}</div>`)}
                                </div>
                                <div class="dq-app-copy">
                                    <div class="dq-app-name">${esc(name)}</div>
                                    <div class="dq-app-meta">${esc(vendorName(vendor))} · ${esc(source === 'manual' ? t('quickAddedManually') : t('quickDetectedAutomatically'))}</div>
                                </div>
                            </div>
                        `}).join('')}
                        <div class="dq-app-card dq-app-add" data-action="add-gpu-updater" tabindex="0" role="button">
                            <div class="dq-app-art"><div class="dq-app-fallback">+</div></div>
                            <div class="dq-app-copy">
                                <div class="dq-app-name">${t('quickAddApp')}</div>
                                <div class="dq-app-meta">${t('quickAddUpdaterDesc')}</div>
                            </div>
                        </div>
                    </div>
                    <div class="dq-gpu-guidance">
                        <p><strong>${esc(t('gpuUpdaterAdminNoticeTitle'))}</strong> ${esc(t('gpuUpdaterAdminNoticeText'))}</p>
                        <p><strong>${esc(t('gpuUpdaterSessionNoticeTitle'))}</strong> ${esc(t('gpuUpdaterSessionNoticeText'))}</p>
                    </div>
                </section>
            `;
        }
        function storageSizeText(bytes, empty = '0 B') {
            const value = Number(bytes || 0);
            if (!Number.isFinite(value) || value <= 0) return empty;
            const units = ['B', 'KB', 'MB', 'GB', 'TB'];
            let amount = value;
            let index = 0;
            while (amount >= 1024 && index < units.length - 1) {
                amount /= 1024;
                index++;
            }
            const digits = index >= 3 ? 1 : index >= 2 ? 0 : 0;
            return `${amount.toFixed(digits)} ${units[index]}`;
        }

        function storageStateText(state) {
            if (state === 'informed') return 'informado pela origem';
            if (state === 'mixed') return 'valores mistos';
            if (state === 'estimated') return 'estimativa';
            if (state === 'partial') return 'cálculo parcial';
            if (state === 'pending') return 'pendente';
            if (state === 'unavailable') return 'não calculado';
            if (state === 'residual') return 'não classificado';
            return 'calculado';
        }

        function storageNodeSizeText(node) {
            const size = Number(node?.sizeBytes || 0);
            if (node?.state === 'unavailable' && size <= 0) return 'Não calculado';
            if (node?.state === 'pending' && size <= 0) return 'Pendente';
            if (node?.state === 'partial') return size > 0 ? `${storageSizeText(size)}+` : 'Parcial';
            return storageSizeText(size);
        }

        function storageTabs() {
            return `<div class="dq-storage-tabs" role="tablist" aria-label="Armazenamento">
                <button class="dq-storage-tab ${storageView === 'overview' ? 'active' : ''}" data-storage-view="overview" tabindex="0">Uso do disco</button>
                <button class="dq-storage-tab ${storageView === 'programs' ? 'active' : ''}" data-storage-view="programs" tabindex="0">Programas instalados</button>
            </div>`;
        }

        function storageStructureSignature(categories) {
            return (categories || []).map(category => {
                const children = Array.isArray(category?.children) ? category.children : [];
                return `${category?.key || ''}:${children.map(child => {
                    const items = Array.isArray(child?.children) ? child.children : [];
                    return `${child?.key || ''}[${items.map(item => item?.key || '').join(',')}]`;
                }).join(';')}`;
            }).join('|');
        }

        function storageStatusMessage() {
            if (storageStatus?.error) return storageStatus.error;
            if (storageStatus?.calculating) {
                if (Number(storageStatus?.progressTotal || 0) > 0)
                    return `${Number(storageStatus?.progressCurrent || 0)}/${Number(storageStatus?.progressTotal || 0)} · ${storageStatus?.progressLabel || 'Lendo…'}`;
                return 'Preparando leitura…';
            }
            if (storageStatus?.complete === false && storageStatus?.scannedAt)
                return 'Leitura parcial salva; ela continuará na próxima atualização.';
            if (storageStatus?.scannedAt) return `Última análise: ${dateText(storageStatus.scannedAt)}`;
            return 'Os valores conhecidos serão calculados em segundo plano.';
        }

        function storageSegmentsMarkup(drive) {
            const categories = Array.isArray(drive?.categories) ? drive.categories : [];
            const total = Math.max(Number(drive?.totalBytes || 0), 1);
            const known = categories.reduce((sum, item) => sum + Number(item?.sizeBytes || 0), 0);
            const categorized = categories.filter(item => Number(item?.sizeBytes || 0) > 0).map(item => {
                const width = Math.max(0, Math.min(100, Number(item.sizeBytes || 0) / total * 100));
                return `<span class="dq-storage-segment ${esc(item.key || '')}" style="width:${width}%" title="${esc(item.label || '')}: ${esc(storageSizeText(item.sizeBytes))}"></span>`;
            }).join('');
            const readingBytes = storageStatus?.calculating
                ? Math.max(0, Number(drive?.usedBytes || 0) - known)
                : 0;
            const reading = readingBytes > 0
                ? `<span class="dq-storage-segment reading" style="width:${Math.min(100, readingBytes / total * 100)}%" title="Lendo: ${esc(storageSizeText(readingBytes))}"></span>`
                : '';
            const availableBytes = Math.max(0, Number(drive?.availableBytes || 0));
            const available = `<span class="dq-storage-segment available" style="width:${Math.min(100, availableBytes / total * 100)}%" title="Disponível: ${esc(storageSizeText(availableBytes))}"></span>`;
            return categorized + reading + available;
        }

        function storageLegendMarkup() {
            const entries = [
                ['games', 'Jogos'],
                ['applications', 'Aplicativos'],
                ['doorpi', 'Doorpi'],
                ['windows', 'Windows e sistema'],
                ['other', 'Outros arquivos'],
                ['available', 'Disponível']
            ];
            if (storageStatus?.calculating) entries.push(['reading', 'Lendo']);
            return entries.map(([key, label]) => `<span class="dq-storage-legend-item"><span class="dq-storage-legend-dot ${key}"></span>${label}</span>`).join('');
        }

        function storageDriveArtwork(kind = 'fixed') {
            const removable = kind === 'removable';
            return `<span class="dq-storage-drive-art" aria-hidden="true"><svg viewBox="0 0 48 48" fill="none" stroke="currentColor" stroke-width="1.45" stroke-linecap="round" stroke-linejoin="round"><rect x="8" y="8" width="32" height="32" rx="7"/><path d="M13 30h22M15 15h18l3 12H12l3-12Z"/><circle cx="32.5" cy="34.5" r="1.5" fill="currentColor" stroke="none"/>${removable ? '<path d="M21 34h6M24 27v7M21.5 29.5 24 27l2.5 2.5"/>' : '<path d="M15 35h9"/>'}</svg></span>`;
        }

        function storageDriveTabMarkup(item, selectedDrive, compact = false) {
            const total = Math.max(1, Number(item?.totalBytes || 0));
            const usedPercent = Math.round(Math.max(0, Math.min(100, Number(item?.usedBytes || 0) / total * 100)));
            return `<button class="dq-drive-tab ${compact ? 'compact ' : ''}${item?.root === selectedDrive?.root ? 'active' : ''}" data-storage-root="${esc(item?.root || '')}" tabindex="0">${storageDriveArtwork(item?.kind)}<span class="dq-storage-drive-copy"><strong>${esc(item?.label || item?.root || 'Disco')}</strong><small data-storage-drive-free>${esc(storageSizeText(item?.availableBytes))} livres de ${esc(storageSizeText(item?.totalBytes))}</small><span class="dq-storage-drive-track"><i data-storage-drive-track style="width:${usedPercent}%"></i></span></span></button>`;
        }

        function storageCategoryMarkup(category) {
            const children = Array.isArray(category?.children) ? category.children : [];
            const expanded = expandedStorageCategories.has(category?.key);
            const childrenMarkup = expanded && children.length
                ? `<div class="dq-storage-children">${children.map(child => {
                    const grandchildren = Array.isArray(child?.children) ? child.children : [];
                    const childNodeKey = `child|${category?.key || ''}|${child?.key || ''}`;
                    return `<div class="dq-storage-child" data-storage-node="${esc(childNodeKey)}">
                        <span>${esc(child.label || child.key || '')}<small class="dq-storage-state dq-storage-node-state">${esc(storageStateText(child.state))}</small></span>
                        <span class="dq-storage-node-size">${esc(storageNodeSizeText(child))}</span>
                        ${grandchildren.length ? `<div class="dq-storage-grandchildren">${grandchildren.map(item => `
                            <div class="dq-storage-grandchild" data-storage-node="${esc(`item|${category?.key || ''}|${child?.key || ''}|${item?.key || ''}`)}"><span>${esc(item.label || item.key || '')}<small class="dq-storage-state dq-storage-node-state">${esc(storageStateText(item.state))}</small></span><span class="dq-storage-node-size">${esc(storageNodeSizeText(item))}</span></div>
                        `).join('')}</div>` : ''}
                    </div>`;
                }).join('')}</div>`
                : '';
            return `<div class="dq-storage-category is-${esc(category?.key || 'other')}" data-storage-node="${esc(`category|${category?.key || ''}`)}">
                <button class="dq-storage-category-head" data-storage-category="${esc(category?.key || '')}" tabindex="0" aria-expanded="${expanded}">
                    <span class="dq-storage-name">${esc(category?.label || category?.key || '')}<small class="dq-storage-state dq-storage-node-state">${esc(storageStateText(category?.state))}</small></span>
                    <span class="dq-storage-value dq-storage-node-size">${esc(storageNodeSizeText(category))}</span>
                </button>
                ${childrenMarkup}
            </div>`;
        }

        function storageProgramArtwork(program) {
            const icon = String(program?.iconBase64 || '').trim();
            return icon
                ? `<img src="data:image/png;base64,${esc(icon)}" alt="" loading="lazy" />`
                : `<span>${esc((program?.name || '?').trim().charAt(0).toUpperCase())}</span>`;
        }

        function storageUninstallerIsActive(programId) {
            return uninstallStatus?.programId === programId && uninstallStatus?.status === 'started';
        }

        function storageProgramDetailMarkup(program) {
            if (!program) {
                return `<span class="dq-kicker">Gerenciador</span><h3>Nenhum programa selecionado</h3><p>Escolha um item da lista para conferir seus dados.</p>`;
            }
            const status = uninstallStatus?.programId === program.id ? uninstallStatus.message : '';
            const uninstallerActive = storageUninstallerIsActive(program.id);
            return `<span class="dq-program-mark">${storageProgramArtwork(program)}</span>
                <span class="dq-kicker">Programa selecionado</span>
                <h3>${esc(program.name || 'Programa')}</h3>
                <p>${esc(program.publisher || 'Editor não informado')}${program.version ? ` · versão ${esc(program.version)}` : ''}</p>
                <div class="dq-storage-program-facts"><span>Tamanho · ${esc(storageSizeText(program.sizeBytes, 'Não informado'))}</span><span>Unidade · ${esc(program.installRoot || 'Não informada')}</span><span class="dq-storage-program-status" ${status ? '' : 'hidden'}>${esc(status)}</span></div>
                <p>${program.canUninstall ? 'O desinstalador oficial abrirá em primeiro plano e o controle passará a operar o mouse.' : 'Este programa não informou um desinstalador ao Windows.'}</p>
                <div class="dq-storage-program-actions"><button class="dq-program-action" data-cancel-storage-program="${esc(program.id)}" tabindex="0">Cancelar</button><button class="dq-program-action danger" data-confirm-uninstall="${esc(program.id)}" tabindex="0" ${program.canUninstall ? '' : 'disabled'}>${program.canUninstall ? (uninstallerActive ? 'Retornar' : 'Abrir desinstalador') : 'Indisponível'}</button></div>`;
        }

        function storageProgramsForSelectedDrive() {
            const drives = Array.isArray(storageStatus?.drives) ? storageStatus.drives : [];
            const drive = drives.find(item => item.root === selectedStorageRoot) || drives[0] || null;
            const primaryRoot = String(drives[0]?.root || '').toUpperCase();
            const currentRoot = String(drive?.root || '').toUpperCase();
            return (Array.isArray(storagePrograms?.programs) ? storagePrograms.programs : [])
                .filter(program => {
                    const root = String(program.installRoot || '').toUpperCase();
                    return root ? root === currentRoot : currentRoot === primaryRoot;
                })
                .sort((a, b) => Number(b.sizeBytes || 0) - Number(a.sizeBytes || 0) || String(a.name || '').localeCompare(String(b.name || ''), 'pt-BR'));
        }

        function storageProgramRowsMarkup(programs) {
            return programs.map(program => {
                const expanded = program.id === selectedStorageProgramId;
                const details = expanded ? storageProgramInlineDetailMarkup(program) : '';
                return `<div class="dq-program-row ${expanded ? 'is-selected' : ''}"><button class="dq-program-main" data-storage-program="${esc(program.id)}" tabindex="0" aria-expanded="${expanded}"><span class="dq-program-mark">${storageProgramArtwork(program)}</span><span class="dq-program-copy"><span class="dq-program-name">${esc(program.name || 'Programa')}</span><span class="dq-program-meta">${esc(program.publisher || 'Aplicativo do Windows')}</span></span><span class="dq-program-intent"><span class="dq-storage-value">${esc(storageSizeText(program.sizeBytes, '—'))}</span><small>${expanded ? 'Opções abertas' : 'Opções  ›'}</small></span></button>${details}</div>`;
            }).join('');
        }

        function storageProgramListMarkup(programs) {
            if (programs.length) return storageProgramRowsMarkup(programs);
            const message = storagePrograms?.error || (!storagePrograms
                ? 'Carregando programas do Windows…'
                : storageProgramQuery.trim()
                    ? t('storageNoProgramMatches')
                    : 'Nenhum programa identificado nesta unidade.');
            return `<div class="dq-storage-message">${esc(message)}</div>`;
        }

        function storageProgramInlineDetailMarkup(program) {
            const status = uninstallStatus?.programId === program.id ? uninstallStatus.message : '';
            const phase = uninstallStatus?.programId === program.id ? uninstallStatus.status : '';
            const uninstallerActive = phase === 'started';
            const processing = phase === 'preparing' || phase === 'direct';
            const actionLabel = !program.canUninstall ? 'Indisponível'
                : uninstallerActive ? 'Retornar'
                : phase === 'direct' ? 'Remoção solicitada'
                : processing ? 'Solicitando…' : 'Desinstalar';
            return `<div class="dq-program-inline-detail" data-storage-program-detail="${esc(program.id)}"><div class="dq-program-inline-copy"><div class="dq-program-inline-facts"><span>Tamanho · ${esc(storageSizeText(program.sizeBytes, 'Não informado'))}</span><span>Unidade · ${esc(program.installRoot || 'Não informada')}</span>${program.version ? `<span>Versão · ${esc(program.version)}</span>` : ''}</div><p class="dq-program-inline-note">${program.canUninstall ? (uninstallerActive ? 'Use Retornar para trazer o desinstalador novamente ao primeiro plano.' : 'O Windows pode remover este item diretamente ou abrir sua ferramenta oficial de desinstalação.') : 'Este programa não informou uma ação de desinstalação ao Windows.'}</p></div><div class="dq-storage-program-actions"><button class="dq-program-action" data-cancel-storage-program="${esc(program.id)}" tabindex="0">Cancelar</button><button class="dq-program-action danger" data-confirm-uninstall="${esc(program.id)}" data-can-uninstall="${program.canUninstall}" tabindex="0" ${program.canUninstall && !processing ? '' : 'disabled'}>${actionLabel}</button></div><span class="dq-storage-program-status" ${status ? '' : 'hidden'}>${esc(status)}</span></div>`;
        }

        function toggleStorageProgramExpansion(overlay, id, focusAction = true) {
            const programs = storageProgramsForSelectedDrive();
            const program = programs.find(item => item.id === id);
            if (!program) return;
            const opening = selectedStorageProgramId !== id;
            selectedStorageProgramId = opening ? id : '';
            overlay.querySelectorAll('.dq-program-row').forEach(row => {
                const main = row.querySelector('[data-storage-program]');
                const rowId = main?.dataset.storageProgram || '';
                const expanded = opening && rowId === id;
                row.classList.toggle('is-selected', expanded);
                main?.setAttribute('aria-expanded', String(expanded));
                const label = main?.querySelector('.dq-program-intent small');
                if (label) label.textContent = expanded ? 'Opções abertas' : 'Opções  ›';
                row.querySelector('.dq-program-inline-detail')?.remove();
                if (expanded) row.insertAdjacentHTML('beforeend', storageProgramInlineDetailMarkup(program));
            });
            requestAnimationFrame(() => {
                const target = opening && focusAction
                    ? overlay.querySelector(`[data-confirm-uninstall="${CSS.escape(id)}"]`)
                    : overlay.querySelector(`[data-storage-program="${CSS.escape(id)}"]`);
                target?.focus();
            });
        }

        function storageOverviewContent() {
            const drives = Array.isArray(storageStatus?.drives) ? storageStatus.drives : [];
            if (!selectedStorageRoot || !drives.some(drive => drive.root === selectedStorageRoot))
                selectedStorageRoot = drives[0]?.root || '';
            const drive = drives.find(item => item.root === selectedStorageRoot) || drives[0];
            if (!drive) {
                const loading = !storageStatus;
                return `<section class="dq-content dq-storage-page"><div class="dq-kicker">Sistema</div><h1 class="dq-heading">${t('quickStorageLabel')}</h1><p class="dq-sub">${loading ? 'Lendo unidades, capacidade e distribuição do conteúdo.' : 'Não foi possível encontrar uma unidade de armazenamento.'}</p><section class="dq-storage-loading-panel" aria-live="polite"><div class="dq-storage-loading-state">${loading ? '<span class="dq-storage-loading-ring" aria-hidden="true"></span>' : ''}<strong>${loading ? 'Carregando armazenamento…' : esc(storageStatus?.error || 'Nenhum disco disponível.')}</strong></div></section></section>`;
            }
            const categories = Array.isArray(drive.categories) ? drive.categories : [];
            const structure = storageStructureSignature(categories);
            const total = Math.max(1, Number(drive.totalBytes || 0));
            const usedPercent = Math.round(Math.max(0, Math.min(100, Number(drive.usedBytes || 0) / total * 100)));
            const programs = storageProgramsForSelectedDrive();
            const categoryRows = categories.map(category => {
                const detail = category?.state === 'pending' ? t('quickAnalyzing') : '';
                return `<button class="dq-storage-console-row" data-storage-overview-category="${esc(category?.key || '')}" data-storage-open-category="${esc(category?.key || '')}" tabindex="0"><span class="dq-storage-legend-dot ${esc(category?.key || 'other')}"></span><span class="dq-storage-console-copy"><strong>${esc(category?.label || category?.key || '')}</strong>${detail ? '<small>'+esc(detail)+'</small>' : ''}</span><span class="dq-storage-console-value"><strong>${esc(storageNodeSizeText(category))}</strong><small>›</small></span></button>`;
            }).join('');
            return `<section class="dq-content dq-storage-page">
                <h1 class="dq-heading">${t('quickStorageLabel')}</h1>

                <div class="dq-storage-overview-console">
                    <section class="dq-storage-capacity-panel">
                        <div class="dq-storage-drive-strip"><div class="dq-storage-drive-strip-title"><span>${t('quickDrives')}</span></div><div class="dq-drive-tabs">${drives.map(item => storageDriveTabMarkup(item, drive)).join('')}</div><button class="dq-action compact" data-action="refresh-storage" tabindex="0"><span class="dq-action-label">${t('quickAnalyze')}</span><span class="dq-action-ico">${iconSvg('refresh', storageStatus?.calculating ? 'dq-spin' : '')}</span></button></div>
                        <div class="dq-storage-capacity-main" data-storage-stat="availableBytes"><span>${t('quickDiskAvailable')}</span><strong>${esc(storageSizeText(drive.availableBytes))}</strong><small data-storage-used-percent>${usedPercent}% ${t('quickDiskUsed')}</small></div>
                        <div class="dq-storage-bar" aria-label="Distribuição do disco">${storageSegmentsMarkup(drive)}</div>
                        <div class="dq-storage-summary">
                            <div class="dq-storage-stat" data-storage-stat="totalBytes"><span>${t('quickCapacity')}</span><strong>${esc(storageSizeText(drive.totalBytes))}</strong></div>
                            <div class="dq-storage-stat" data-storage-stat="usedBytes"><span>${t('quickUsed')}</span><strong>${esc(storageSizeText(drive.usedBytes))}</strong></div>
                            <div class="dq-storage-stat" data-storage-stat="reservedBytes"><span>${t('quickReserved')}</span><strong>${esc(storageSizeText(drive.reservedBytes))}</strong></div>
                        </div>
                        <div class="dq-storage-toolbar"><span class="dq-storage-message dq-storage-progress">${esc(storageStatusMessage())}</span></div>
                    </section>
                    <section class="dq-storage-category-panel"><div class="dq-storage-category-title"><strong>${t('quickUsage')}</strong></div><div class="dq-storage-console-list">${categoryRows || `<div class="dq-storage-message">${esc(storageStatus?.error || 'Calculando categorias…')}</div>`}</div><div class="dq-storage-category-actions"><button class="dq-storage-remove-programs" data-storage-open-programs="true" tabindex="0"><span><strong>${t('quickRemovePrograms')}</strong></span><b>›</b></button></div></section>
                </div>
            </section>`;
        }

        function storageProgramsContent() {
            const drives = Array.isArray(storageStatus?.drives) ? storageStatus.drives : [];
            if (!selectedStorageRoot || !drives.some(drive => drive.root === selectedStorageRoot))
                selectedStorageRoot = drives[0]?.root || '';
            const drive = drives.find(item => item.root === selectedStorageRoot) || drives[0] || null;
            const programs = filterStorageProgramsByName(storageProgramsForSelectedDrive(), storageProgramQuery);
            if (selectedStorageProgramId && !programs.some(program => program.id === selectedStorageProgramId))
                selectedStorageProgramId = '';
            const knownProgramBytes = programs.reduce((sum, program) => sum + Math.max(0, Number(program.sizeBytes || 0)), 0);
            return `<section class="dq-content dq-storage-page dq-storage-programs-page">
                <div class="dq-kicker">Armazenamento</div>
                <h1 class="dq-heading">${t('quickRemovePrograms')}</h1>
                <p class="dq-sub">Software registrado no Windows. Selecione um item para ver seus detalhes e opções.</p>
                <div class="dq-storage-level-toolbar"><button class="dq-storage-back" data-storage-view="overview" tabindex="0">‹ Uso do disco</button><div class="dq-drive-tabs">${drives.map(item => storageDriveTabMarkup(item, drive, true)).join('')}</div><button class="dq-action compact" data-action="refresh-programs" tabindex="0"><span class="dq-action-label">Atualizar</span><span class="dq-action-ico">${iconSvg('refresh')}</span></button></div>
                <section class="dq-storage-category-detail-panel"><header class="dq-storage-category-detail-head"><div><span class="dq-storage-kicker">Nesta unidade</span><h2 data-storage-program-count aria-live="polite">${programs.length} ${programs.length === 1 ? 'programa' : 'programas'}</h2></div><strong data-storage-program-total>${esc(storageSizeText(knownProgramBytes, 'Tamanho não informado'))}</strong></header>
                    <input class="dq-storage-program-search" data-storage-program-search type="search" autocomplete="off" spellcheck="false" aria-label="${esc(t('storageSearchPrograms'))}" placeholder="${esc(t('storageSearchPrograms'))}" value="${esc(storageProgramQuery)}" />
                    <div class="dq-storage-vertical-list dq-program-list">${storageProgramListMarkup(programs)}</div>
                </section>
            </section>`;
        }

        function storageCategoryDetailRowsMarkup(category) {
            const children = Array.isArray(category?.children) ? category.children : [];
            if (!children.length) {
                return `<article class="dq-storage-node-group" data-storage-detail-node="__self__"><span class="dq-storage-node-group-head"><strong>${esc(category?.label || 'Categoria')}</strong><span data-storage-detail-size>${esc(storageNodeSizeText(category))}</span></span><span class="dq-storage-node-items"><span class="dq-storage-node-item"><span>Nenhuma subdivisão disponível para esta categoria.</span></span></span></article>`;
            }
            return children.map(child => {
                const items = Array.isArray(child?.children) ? child.children : [];
                return `<article class="dq-storage-node-group" data-storage-detail-node="${esc(child?.key || '')}"><span class="dq-storage-node-group-head"><strong>${esc(child?.label || child?.key || 'Conteúdo')}</strong><span data-storage-detail-size>${esc(storageNodeSizeText(child))}</span></span>${items.length ? `<span class="dq-storage-node-items">${items.map(item => `<span class="dq-storage-node-item" data-storage-detail-item="${esc(item?.key || '')}"><span>${esc(item?.label || item?.key || 'Item')}</span><strong>${esc(storageNodeSizeText(item))}</strong></span>`).join('')}</span>` : ''}</article>`;
            }).join('');
        }

        function storageCategoryContent() {
            const drives = Array.isArray(storageStatus?.drives) ? storageStatus.drives : [];
            const drive = drives.find(item => item.root === selectedStorageRoot) || drives[0] || null;
            const categories = Array.isArray(drive?.categories) ? drive.categories : [];
            const category = categories.find(item => item.key === selectedStorageCategoryKey) || categories[0] || null;
            if (category) selectedStorageCategoryKey = category.key || '';
            const rows = storageCategoryDetailRowsMarkup(category);
            return `<section class="dq-content dq-storage-page dq-storage-category-view"><div class="dq-kicker">Armazenamento</div><h1 class="dq-heading">${esc(category?.label || 'Detalhes da categoria')}</h1><p class="dq-sub">Veja como esta categoria está distribuída na unidade selecionada.</p><div class="dq-storage-level-toolbar"><button class="dq-storage-back" data-storage-view="overview" tabindex="0">‹ Uso do disco</button><div class="dq-drive-tabs">${drives.map(item => storageDriveTabMarkup(item, drive, true)).join('')}</div></div><section class="dq-storage-category-detail-panel" data-storage-detail-category="${esc(category?.key || '')}"><header class="dq-storage-category-detail-head"><div><span class="dq-storage-kicker" data-storage-detail-drive>${esc(drive?.label || 'Unidade')}</span><h2>Distribuição da categoria</h2></div><strong data-storage-category-total>${esc(storageNodeSizeText(category))}</strong></header><div class="dq-storage-vertical-list" data-storage-detail-scroll tabindex="0" data-storage-detail-structure="${esc(storageStructureSignature([category]))}">${rows}</div></section></section>`;
        }

        function storageProgramDetailContent() {
            const programs = storageProgramsForSelectedDrive();
            const program = programs.find(item => item.id === selectedStorageProgramId) || programs[0] || null;
            if (!program) { storageView = 'programs'; return storageProgramsContent(); }
            selectedStorageProgramId = program.id;
            const status = uninstallStatus?.programId === program.id ? uninstallStatus.message : '';
            return `<section class="dq-content dq-storage-page dq-storage-program-detail-view"><div class="dq-kicker">${t('quickRemovePrograms')}</div><h1 class="dq-heading">Detalhes do programa</h1><p class="dq-sub">Confira o item antes de abrir o desinstalador fornecido pelo Windows.</p><div class="dq-storage-level-toolbar"><button class="dq-storage-back" data-storage-view="programs" tabindex="0">‹ Lista de programas</button></div><section class="dq-storage-program-detail-page"><div class="dq-storage-program-hero"><span class="dq-program-mark">${storageProgramArtwork(program)}</span><div class="dq-storage-program-hero-copy"><span class="dq-storage-kicker">Programa selecionado</span><h2>${esc(program.name || 'Programa')}</h2><p>${esc(program.publisher || 'Editor não informado')}${program.version ? ` · versão ${esc(program.version)}` : ''}</p></div></div><div class="dq-storage-program-facts"><span>Tamanho · ${esc(storageSizeText(program.sizeBytes, 'Não informado'))}</span><span>Unidade · ${esc(program.installRoot || 'Não informada')}</span><span class="dq-storage-program-status" ${status ? '' : 'hidden'}>${esc(status)}</span></div><p class="dq-storage-program-guidance">${program.canUninstall ? 'O Doorpi abrirá o desinstalador oficial em primeiro plano e liberará o mouse. Ao voltar, a lista será atualizada automaticamente.' : 'Este item não informou uma ação de desinstalação ao Windows.'}</p><div class="dq-storage-program-actions"><button class="dq-program-action" data-cancel-storage-program="${esc(program.id)}" tabindex="0">Cancelar</button><button class="dq-program-action danger" data-confirm-uninstall="${esc(program.id)}" tabindex="0" ${program.canUninstall ? '' : 'disabled'}>${program.canUninstall ? 'Abrir desinstalador' : 'Indisponível'}</button></div></section></section>`;
        }

        function storageContent() {
            if (storageView === 'category') return storageCategoryContent();
            if (storageView === 'programs') return storageProgramsContent();
            if (storageView === 'program-detail') return storageProgramDetailContent();
            return storageOverviewContent();
        }

        function simpleContent(title, sub, actionLabel, action) {
            return `
                <section class="dq-content">
                    <div class="dq-kicker">${t('quickPanel')}</div>
                    <h1 class="dq-heading">${title}</h1>
                    <p class="dq-sub">${sub}</p>
                    <div class="dq-actions">
                        <button class="dq-action primary" data-action="${action}" tabindex="0"><span class="dq-action-label">${actionLabel}</span><span class="dq-action-ico">${iconSvg('arrowRight')}</span></button>
                    </div>
                </section>
            `;
        }

        function content() {
            if (!section) return '';
            if (section === 'updates') {
                if (updateView === 'doorpi') return doorpiDetail();
                if (updateView === 'windows') return windowsDetail();
                if (updateView === 'gpu') return gpuDetail();
                return updatesHub();
            }
            if (section === 'users') return simpleContent(t('navChangeUser'), t('quickSwitchUserDesc'), t('navChangeUser'), 'open-users');
            if (section === 'storage') return storageContent();
            if (section === 'screenshots') return window.DoorpiScreenshotGallery?.renderInto?.(null, 'quick') || `<section class="dq-content"><h1 class="dq-heading">${t('screenshotGalleryTitle')}</h1></section>`;
            if (section === 'sound') return soundContent();
            if (section === 'connectivity') {
                if (connectivityView === 'bluetooth') return bluetoothContent();
                if (connectivityView === 'wifi') return wifiContent();
                return connectivityHub();
            }
            if (section === 'power') return powerContent();
            return simpleContent(t('navSettings'), t('quickSettingsDesc'), t('quickOpenSettings'), 'open-settings');
        }

        function contentFocusFor(sectionId) {
            if (!sectionId) return '.dq-menu-btn';
            if (sectionId === 'updates') {
                if (updateView !== 'hub') return '[data-update-view="hub"]';
                return '.dq-card';
            }
            if (sectionId === 'power') return '.dq-action';
            if (sectionId === 'storage') {
                if (storageView === 'programs') return '[data-storage-program-search]';
                if (storageView === 'program-detail') return '[data-storage-view="programs"]';
                if (storageView === 'category') return '[data-storage-detail-scroll]';
                return '.dq-drive-tab.active';
            }
            if (sectionId === 'screenshots') return '.shot-game-card, .shot-photo-card, .shot-empty';
            if (sectionId === 'sound') return '.sound-focus';
            if (sectionId === 'connectivity') {
                if (connectivityView === 'bluetooth') return '.bluetooth-focus';
                if (connectivityView === 'wifi') return '.wifi-focus';
                return '.dq-card';
            }
            return `.dq-menu-btn[data-section="${sectionId}"]`;
        }

        function currentFocusSelector() {
            const el = document.activeElement;
            if (!el?.closest?.('#doorpiQuickPanel')) return null;
            if (el.matches('.dq-release-notes')) return '.dq-release-notes';
            if (el.dataset?.action) return `[data-action="${el.dataset.action}"]`;
            if (el.dataset?.updateView) return `[data-update-view="${el.dataset.updateView}"]`;
            if (el.dataset?.storageView) return `[data-storage-view="${el.dataset.storageView}"]`;
            if (el.dataset?.storageRoot) return `[data-storage-root="${CSS.escape(el.dataset.storageRoot)}"]`;
            if (el.dataset?.storageCategory) return `[data-storage-category="${CSS.escape(el.dataset.storageCategory)}"]`;
            if (el.matches('[data-storage-program-search]')) return '[data-storage-program-search]';
            if (el.dataset?.storageProgram) return `[data-storage-program="${CSS.escape(el.dataset.storageProgram)}"]`;
            if (el.dataset?.cancelStorageProgram) return `[data-cancel-storage-program="${CSS.escape(el.dataset.cancelStorageProgram)}"]`;
            if (el.dataset?.uninstallProgram) return `[data-uninstall-program="${CSS.escape(el.dataset.uninstallProgram)}"]`;
            if (el.dataset?.confirmUninstall) return `[data-confirm-uninstall="${CSS.escape(el.dataset.confirmUninstall)}"]`;
            if (el.dataset?.cancelUninstall) return `[data-cancel-uninstall="${CSS.escape(el.dataset.cancelUninstall)}"]`;
            if (el.dataset?.section) return `.dq-menu-btn[data-section="${el.dataset.section}"]`;
            if (el.dataset?.connectivityView) return `[data-connectivity-view="${el.dataset.connectivityView}"]`;
            if (el.dataset?.wifiNetworkId) return `[data-wifi-network-id="${CSS.escape(el.dataset.wifiNetworkId)}"]`;
            if (el.dataset?.wifiAction) return `[data-wifi-action="${el.dataset.wifiAction}"]`;
            if (el.dataset?.soundAction) return `[data-sound-action="${CSS.escape(el.dataset.soundAction)}"]`;
            if (el.dataset?.soundVolumeControl) return `[data-sound-volume-control="${CSS.escape(el.dataset.soundVolumeControl)}"]`;
            if (el.dataset?.soundDeviceOption) return `[data-sound-device-option="${CSS.escape(el.dataset.soundDeviceOption)}"]`;
            if (el.dataset?.soundItem) return `[data-sound-item="${CSS.escape(el.dataset.soundItem)}"]`;
            if (el.dataset?.shotGame) return `[data-shot-game="${CSS.escape(el.dataset.shotGame)}"]`;
            if (el.dataset?.shotOpen) return `[data-shot-open="${CSS.escape(el.dataset.shotOpen)}"]`;
            if (el.matches('[data-shot-back-games]')) return '[data-shot-back-games]';
            if (el.matches('[data-shot-folder]')) return '[data-shot-folder]';
            if (el.matches('[data-shot-close]')) return '[data-shot-close]';
            if (el.matches('.shot-viewer')) return '.shot-viewer';
            if (el.dataset?.soundSlider) return `[data-sound-slider="${CSS.escape(el.dataset.soundSlider)}"]`;
            if (el.dataset?.btMenuId) return `[data-bt-menu-id="${CSS.escape(el.dataset.btMenuId)}"]`;
            if (el.dataset?.deviceId) return `[data-device-id="${CSS.escape(el.dataset.deviceId)}"]`;
            if (el.dataset?.btAction) return `[data-bt-action="${el.dataset.btAction}"]`;
            if (el.classList.contains('dq-card')) return '.dq-card';
            if (el.classList.contains('dq-action')) return '.dq-action';
            if (el.classList.contains('dq-app-card')) return '.dq-app-card';
            return null;
        }

        function openNavSettings() {
            close();
            if (typeof window._navMenuOpenSettings === 'function') window._navMenuOpenSettings();
            else window.openNavMenu?.(2);
        }

        function requestStorageDataAfterPaint() {
            requestAnimationFrame(() => {
                postToHost?.({ action: 'requestStorageStatus', forceRefresh: false });
                postToHost?.({ action: 'requestStoragePrograms' });
            });
        }

        function requestSectionStatusAfterPaint(requested) {
            if (requested === 'storage') { requestStorageDataAfterPaint(); return; }
            if (requested !== 'updates' && requested !== 'sound') return;
            requestAnimationFrame(() => requestAnimationFrame(() => {
                if (section !== requested || !api.isOpen()) return;
                const actions = requested === 'sound' ? ['requestSoundStatus']
                    : ['requestUpdateStatus', 'requestWindowsUpdateStatus', 'requestGpuUpdateStatus'];
                for (const action of actions) postToHost?.({ action });
            }));
        }

        function enterSection(sectionId = section) {
            const sameSection = section === sectionId;
            if (section === 'connectivity' && sectionId !== 'connectivity' && bluetoothStatus?.discovering)
                postToHost?.({ action: 'stopBluetoothDiscovery' });
            if (section === 'sound' && sectionId !== 'sound') window.DoorpiSoundUI?.closeDrawer?.('quick');
            section = sectionId || 'updates';
            if (section === 'users') {
                window._doorpiUserPickerReturnToQuickPanel = true;
                close();
                postToHost?.({ action: 'requestUsers' });
                return;
            }
            if (section === 'files') {
                close();
                postToHost?.({ action: 'openDoorpiFileExplorer' });
                return;
            }
            if (section === 'settings') {
                openNavSettings();
                return;
            }
            if (section === 'personalization') {
                close();
                window._navMenuOpenPersonalization?.();
                return;
            }
            if (section === 'controls') {
                close();
                window.DoorpiControls?.open?.();
                return;
            }
            if (section === 'connectivity' && !sameSection) connectivityView = 'hub';
            if (section === 'updates' && !sameSection) updateView = 'hub';
            if (section === 'screenshots') {
                window.DoorpiScreenshotGallery?.enter();
                depth = 'content';
                render(contentFocusFor(section));
                return;
            }
            depth = 'content';
            if (sameSection && depth === 'content') {
                const target = document.getElementById('doorpiQuickPanel')?.querySelector(contentFocusFor(section));
                if (target) {
                    target.focus();
                    return;
                }
            }
            render(contentFocusFor(section));
            requestSectionStatusAfterPaint(section);
        }

        function render(focusSelector) {
            const overlay = ensure();
            overlay.classList.toggle('is-menu-only', !section);
            const previousNotes = overlay.querySelector('.dq-release-notes');
            const notesOffset = previousNotes?.scrollTop || 0;
            overlay.innerHTML = `${sidebar()}${content()}`;
            const notes = overlay.querySelector('.dq-release-notes');
            if (notes && notesOffset) notes.scrollTop = notesOffset;
            wire(overlay);
            const sidebarEl = overlay.querySelector('.dq-sidebar');
            if (sidebarEl && overlay.style.display !== 'none' && overlay.classList.contains('visible') && !overlay.classList.contains('has-opened')) {
                sidebarEl.addEventListener('animationend', () => overlay.classList.add('has-opened'), { once: true });
            }
            const requested = focusSelector ? overlay.querySelector(focusSelector) : null;
            const target = requested && !requested.disabled && !requested.hidden ? requested :
                overlay.querySelector('.dq-tab.active, .dq-menu-btn.active') || overlay.querySelector('button');
            requestAnimationFrame(() => {
                const executionLockOpen = document.getElementById('gameLaunchOverlay')
                    ?.classList.contains('execution-lock-visible');
                if (!window.isSessionConflictPopupOpen?.() && !executionLockOpen) target?.focus();
            });
        }

        function wireBluetooth(root) {
            if (section !== 'connectivity' || connectivityView !== 'bluetooth') return;
            window.DoorpiBluetoothUI?.bind?.(root, 'quick', focusSelector => render(focusSelector));
        }

        function wireWifi(root) {
            if (section !== 'connectivity' || connectivityView !== 'wifi') return;
            window.DoorpiWifiUI?.bind?.(root, 'quick', focusSelector => render(focusSelector));
        }

        function wireSound(root) {
            if (section !== 'sound') return;
            window.DoorpiSoundUI?.bind?.(root, 'quick', focusSelector => render(focusSelector));
        }

        function patchBluetoothContent() {
            const overlay = document.getElementById('doorpiQuickPanel');
            const current = overlay?.querySelector('.dq-content');
            if (!current || section !== 'connectivity' || connectivityView !== 'bluetooth') return;
            const focusSelector = currentFocusSelector();
            const template = document.createElement('template');
            template.innerHTML = bluetoothContent().trim();
            const next = template.content.firstElementChild;
            current.replaceWith(next);
            wireBluetooth(next);
            requestAnimationFrame(() => {
                const target = (focusSelector && next.querySelector(focusSelector)) || next.querySelector('.bluetooth-focus');
                target?.focus();
            });
        }

        function scheduleBluetoothContentPatch(immediate = false) {
            if (bluetoothPatchTimer) {
                clearTimeout(bluetoothPatchTimer);
                bluetoothPatchTimer = 0;
            }
            if (immediate) {
                patchBluetoothContent();
                return;
            }
            bluetoothPatchTimer = setTimeout(() => {
                bluetoothPatchTimer = 0;
                patchBluetoothContent();
            }, 120);
        }

        function patchWifiContent() {
            const overlay = document.getElementById('doorpiQuickPanel');
            const current = overlay?.querySelector('.dq-content');
            if (!current || section !== 'connectivity' || connectivityView !== 'wifi') return;
            const focusSelector = currentFocusSelector();
            const template = document.createElement('template');
            template.innerHTML = wifiContent().trim();
            const next = template.content.firstElementChild;
            current.replaceWith(next);
            wireWifi(next);
            requestAnimationFrame(() => {
                const target = (focusSelector && next.querySelector(focusSelector)) || next.querySelector('.wifi-focus');
                target?.focus();
            });
        }

        function patchSoundContent() {
            const overlay = document.getElementById('doorpiQuickPanel');
            const current = overlay?.querySelector('.dq-content');
            if (!current || section !== 'sound') return;
            const focusSelector = currentFocusSelector();
            const template = document.createElement('template');
            template.innerHTML = soundContent().trim();
            const next = template.content.firstElementChild;
            current.replaceWith(next);
            wireSound(next);
            requestAnimationFrame(() => {
                const target = (focusSelector && next.querySelector(focusSelector)) || next.querySelector('.sound-focus');
                target?.focus();
            });
        }

        function wireStorageCategoryButtons(root) {
            root?.querySelectorAll?.('[data-storage-category]').forEach(btn => {
                btn.onclick = () => {
                    const key = btn.dataset.storageCategory || '';
                    if (expandedStorageCategories.has(key)) expandedStorageCategories.delete(key);
                    else expandedStorageCategories.add(key);
                    render(`[data-storage-category="${CSS.escape(key)}"]`);
                };
            });
        }

        function storageNodeMap(categories) {
            const result = new Map();
            (categories || []).forEach(category => {
                result.set(`category|${category?.key || ''}`, category);
                (category?.children || []).forEach(child => {
                    result.set(`child|${category?.key || ''}|${child?.key || ''}`, child);
                    (child?.children || []).forEach(item => {
                        result.set(`item|${category?.key || ''}|${child?.key || ''}|${item?.key || ''}`, item);
                    });
                });
            });
            return result;
        }

        function patchStorageOverview() {
            const overlay = document.getElementById('doorpiQuickPanel');
            const contentEl = overlay?.querySelector('.dq-content');
            if (!contentEl || section !== 'storage' || storageView !== 'overview') return false;
            const drives = Array.isArray(storageStatus?.drives) ? storageStatus.drives : [];
            const drive = drives.find(item => item.root === selectedStorageRoot) || drives[0];
            if (!drive) return false;
            if (!selectedStorageRoot) selectedStorageRoot = drive.root || '';

            const progress = contentEl.querySelector('.dq-storage-progress');
            if (progress) progress.textContent = storageStatusMessage();
            contentEl.querySelectorAll('.dq-drive-tab[data-storage-root]').forEach(tab => {
                const item = drives.find(candidate => candidate.root === tab.dataset.storageRoot);
                if (!item) return;
                const free = tab.querySelector('[data-storage-drive-free]');
                if (free) free.textContent = `${storageSizeText(item.availableBytes)} livres de ${storageSizeText(item.totalBytes)}`;
                const itemTotal = Math.max(1, Number(item.totalBytes || 0));
                const itemUsedPercent = Math.round(Math.max(0, Math.min(100, Number(item.usedBytes || 0) / itemTotal * 100)));
                const track = tab.querySelector('[data-storage-drive-track]');
                if (track) track.style.width = `${itemUsedPercent}%`;
            });
            ['totalBytes', 'usedBytes', 'availableBytes', 'reservedBytes'].forEach(key => {
                const value = contentEl.querySelector(`[data-storage-stat="${key}"] strong`);
                if (value) value.textContent = storageSizeText(drive[key]);
            });
            const usedPercent = Math.round(Math.max(0, Math.min(100, Number(drive.usedBytes || 0) / Math.max(1, Number(drive.totalBytes || 0)) * 100)));
            const usedPercentLabel = contentEl.querySelector('[data-storage-used-percent]');
            if (usedPercentLabel) usedPercentLabel.textContent = `${usedPercent}% ${t('quickDiskUsed')}`;
            const bar = contentEl.querySelector('.dq-storage-bar');
            if (bar) bar.innerHTML = storageSegmentsMarkup(drive);
            const legend = contentEl.querySelector('.dq-storage-legend');
            if (legend) legend.innerHTML = storageLegendMarkup();
            const refreshIcon = contentEl.querySelector('[data-action="refresh-storage"] .dq-action-ico svg');
            refreshIcon?.classList.toggle('dq-spin', !!storageStatus?.calculating);

            const categories = Array.isArray(drive.categories) ? drive.categories : [];
            const consoleList = contentEl.querySelector('.dq-storage-console-list');
            if (consoleList) {
                const categoryMap = new Map(categories.map(category => [category?.key || '', category]));
                consoleList.querySelectorAll('[data-storage-overview-category]').forEach(row => {
                    const category = categoryMap.get(row.dataset.storageOverviewCategory || '');
                    const value = row.querySelector('.dq-storage-console-value strong');
                    if (category && value) value.textContent = storageNodeSizeText(category);
                });
                return true;
            }
            const list = contentEl.querySelector('.dq-storage-list');
            if (!list) return false;
            const nextStructure = storageStructureSignature(categories);
            if (list.dataset.storageStructure !== nextStructure) {
                const active = document.activeElement;
                const focusSelector = active?.closest?.('.dq-storage-list') ? currentFocusSelector() : '';
                const previousScrollTop = contentEl.scrollTop;
                list.innerHTML = categories.map(storageCategoryMarkup).join('');
                list.dataset.storageStructure = nextStructure;
                wireStorageCategoryButtons(list);
                contentEl.scrollTop = previousScrollTop;
                if (focusSelector) requestAnimationFrame(() => list.querySelector(focusSelector)?.focus());
                return true;
            }

            const nodes = storageNodeMap(categories);
            list.querySelectorAll('[data-storage-node]').forEach(element => {
                const node = nodes.get(element.dataset.storageNode || '');
                if (!node) return;
                const size = element.querySelector(':scope > .dq-storage-node-size, :scope > button .dq-storage-node-size');
                const state = element.querySelector(':scope > span .dq-storage-node-state, :scope > button .dq-storage-node-state');
                if (size) size.textContent = storageNodeSizeText(node);
                if (state) state.textContent = storageStateText(node.state);
            });
            return true;
        }

        function patchStorageCategoryDetail() {
            const overlay = document.getElementById('doorpiQuickPanel');
            const panel = overlay?.querySelector('[data-storage-detail-category]');
            if (!panel || section !== 'storage' || storageView !== 'category') return false;
            const drives = Array.isArray(storageStatus?.drives) ? storageStatus.drives : [];
            const drive = drives.find(item => item.root === selectedStorageRoot) || drives[0];
            const categories = Array.isArray(drive?.categories) ? drive.categories : [];
            const category = categories.find(item => item.key === selectedStorageCategoryKey);
            if (!category) return true;

            const total = panel.querySelector('[data-storage-category-total]');
            if (total) total.textContent = storageNodeSizeText(category);
            const driveLabel = panel.querySelector('[data-storage-detail-drive]');
            if (driveLabel) driveLabel.textContent = drive?.label || 'Unidade';
            const list = panel.querySelector('.dq-storage-vertical-list');
            if (!list) return true;
            const nextStructure = storageStructureSignature([category]);
            if (list.dataset.storageDetailStructure !== nextStructure) {
                const focusedKey = document.activeElement?.closest?.('[data-storage-detail-node]')?.dataset.storageDetailNode || '';
                const scrollTop = list.scrollTop;
                list.innerHTML = storageCategoryDetailRowsMarkup(category);
                list.dataset.storageDetailStructure = nextStructure;
                list.scrollTop = scrollTop;
                if (focusedKey) requestAnimationFrame(() => list.querySelector(`[data-storage-detail-node="${CSS.escape(focusedKey)}"]`)?.focus());
                return true;
            }

            const children = Array.isArray(category.children) ? category.children : [];
            const nodes = new Map((children.length ? children : [category]).map(node => [children.length ? String(node?.key || '') : '__self__', node]));
            list.querySelectorAll('[data-storage-detail-node]').forEach(row => {
                const node = nodes.get(row.dataset.storageDetailNode || '');
                if (!node) return;
                const size = row.querySelector('[data-storage-detail-size]');
                if (size) size.textContent = storageNodeSizeText(node);
                const items = new Map((node.children || []).map(item => [String(item?.key || ''), item]));
                row.querySelectorAll('[data-storage-detail-item]').forEach(itemRow => {
                    const item = items.get(itemRow.dataset.storageDetailItem || '');
                    const itemSize = itemRow.querySelector('strong');
                    if (item && itemSize) itemSize.textContent = storageNodeSizeText(item);
                });
            });
            return true;
        }

        function patchStorageProgramsList(resetScroll = false) {
            const overlay = document.getElementById('doorpiQuickPanel');
            const contentEl = overlay?.querySelector('.dq-storage-programs-page');
            const list = contentEl?.querySelector('.dq-program-list');
            if (!contentEl || !list || section !== 'storage' || storageView !== 'programs') return false;
            const programs = filterStorageProgramsByName(storageProgramsForSelectedDrive(), storageProgramQuery);
            if (selectedStorageProgramId && !programs.some(program => program.id === selectedStorageProgramId))
                selectedStorageProgramId = '';
            const bytes = programs.reduce((sum, program) => sum + Math.max(0, Number(program.sizeBytes || 0)), 0);
            const count = contentEl.querySelector('[data-storage-program-count]');
            const total = contentEl.querySelector('[data-storage-program-total]');
            if (count) count.textContent = `${programs.length} ${programs.length === 1 ? 'programa' : 'programas'}`;
            if (total) total.textContent = storageSizeText(bytes, 'Tamanho não informado');
            const focusedId = document.activeElement?.closest?.('.dq-program-row')?.querySelector('[data-storage-program]')?.dataset.storageProgram || '';
            const scrollTop = resetScroll ? 0 : list.scrollTop;
            list.innerHTML = storageProgramListMarkup(programs);
            list.scrollTop = scrollTop;
            if (focusedId) requestAnimationFrame(() => {
                const next = list.querySelector(`[data-storage-program="${CSS.escape(focusedId)}"]`)
                    || list.querySelector('[data-storage-program]')
                    || contentEl.querySelector('[data-storage-program-search]');
                next?.focus();
            });
            return true;
        }

        function setBusyAction(btn, message) {
            btn.dataset.busy = 'true';
            const label = btn.querySelector('.dq-action-label');
            const icon = btn.querySelector('.dq-action-ico');
            if (label) label.textContent = t('quickChecking');
            if (icon) icon.innerHTML = iconSvg('refresh', 'dq-spin');
            const sub = document.getElementById('doorpiQuickPanel')?.querySelector('.dq-sub');
            if (sub && message) sub.textContent = message;
            btn.focus();
        }

        function patchCheckingStatus(kind, status) {
            if (status?.status !== 'checking') return false;
            if (section !== 'updates' || updateView !== kind) return false;
            const action = kind === 'windows' ? 'check-windows' : 'check-doorpi';
            const btn = document.getElementById('doorpiQuickPanel')?.querySelector(`[data-action="${action}"]`);
            if (!btn) return false;
            const fallback = kind === 'windows'
                ? t('quickCheckingWindows')
                : t('quickCheckingDoorpi');
            setBusyAction(btn, status.message || fallback);
            return true;
        }

        function hasContentTargetToLeft(active) {
            const contentEl = active?.closest?.('#doorpiQuickPanel .dq-content');
            if (!contentEl) return false;
            const ar = active.getBoundingClientRect();
            const activeCenterY = ar.top + ar.height / 2;
            return Array.from(contentEl.querySelectorAll('button, input, select, [tabindex="0"]'))
                .filter(el => el !== active && !el.disabled && el.offsetWidth > 0 && el.offsetHeight > 0)
                .some(el => {
                    const r = el.getBoundingClientRect();
                    const centerX = r.left + r.width / 2;
                    const centerY = r.top + r.height / 2;
                    const verticalOverlap = Math.abs(centerY - activeCenterY) <= Math.max(ar.height, r.height) * 0.9;
                    return centerX < ar.left && verticalOverlap;
                });
        }

        function getQuickPanelContentItems() {
            const contentEl = document.querySelector('#doorpiQuickPanel .dq-content');
            if (!contentEl) return [];
            return Array.from(contentEl.querySelectorAll('button, input, select, [tabindex="0"]'))
                .filter(el => !el.disabled && el.offsetWidth > 0 && el.offsetHeight > 0);
        }

        function findContentTargetToRight(active, items) {
            if (!active || !items.length) return null;
            const activeRect = active.getBoundingClientRect();
            const activeCenterX = activeRect.left + activeRect.width / 2;
            const activeCenterY = activeRect.top + activeRect.height / 2;
            let best = null;
            let bestScore = Number.POSITIVE_INFINITY;

            items.forEach(item => {
                if (item === active) return;
                const rect = item.getBoundingClientRect();
                const centerX = rect.left + rect.width / 2;
                const centerY = rect.top + rect.height / 2;
                if (centerX <= activeCenterX) return;
                const verticalOverlap = Math.min(activeRect.bottom, rect.bottom) - Math.max(activeRect.top, rect.top);
                if (verticalOverlap <= -10) return;
                const score = (centerX - activeCenterX) + Math.abs(centerY - activeCenterY) * 0.25;
                if (score < bestScore) {
                    best = item;
                    bestScore = score;
                }
            });

            return best;
        }

        function wire(overlay) {
            window.DoorpiScreenshotGallery?.wire?.(overlay.querySelector('.dq-screenshot-shell'), 'quick');
            wireBluetooth(overlay.querySelector('.dq-content'));
            wireWifi(overlay.querySelector('.dq-content'));
            wireSound(overlay.querySelector('.dq-content'));
            wireStorageCategoryButtons(overlay);
            const programSearch = overlay.querySelector('[data-storage-program-search]');
            if (programSearch) {
                programSearch._doorpiVkbCallbacks = { onEnter() {}, onCancel() {} };
                programSearch.addEventListener('input', () => {
                    storageProgramQuery = programSearch.value;
                    patchStorageProgramsList(true);
                });
            }
            overlay.onfocusin = event => {
                const target = event.target;
                if (!(target instanceof HTMLElement) || !target.closest('.dq-content')) return;
                requestAnimationFrame(() => {
                    const programList = target.closest('.dq-storage-vertical-list');
                    if (programList) {
                        const itemRect = target.getBoundingClientRect();
                        const listRect = programList.getBoundingClientRect();
                        const maxScroll = Math.max(0, programList.scrollHeight - programList.clientHeight);
                        const top = Math.max(0, Math.min(maxScroll,
                            programList.scrollTop + itemRect.top - listRect.top
                            - (programList.clientHeight - itemRect.height) / 2));
                        programList.scrollTop = top;
                        return;
                    }
                    const screenshotCard = target.closest('.shot-game-card, .shot-photo-card, [data-shot-back-games], [data-shot-folder]');
                    if (screenshotCard) {
                        window.DoorpiScreenshotGallery?.revealFocus?.(screenshotCard);
                        return;
                    }
                    target.scrollIntoView?.({ behavior: 'smooth', block: 'nearest', inline: 'nearest' });
                });
            };
            overlay.querySelectorAll('[data-section]').forEach(btn => {
                btn.addEventListener('click', () => {
                    enterSection(btn.dataset.section || 'updates');
                });
            });
            overlay.querySelectorAll('[data-storage-view]').forEach(btn => {
                btn.addEventListener('click', () => {
                    const previousView = storageView;
                    storageView = btn.dataset.storageView || 'overview';
                    pendingUninstallId = '';
                    if (storageView === 'programs') postToHost?.({ action: 'requestStoragePrograms' });
                    const focusSelector = storageView === 'programs'
                        ? `[data-storage-program="${CSS.escape(selectedStorageProgramId || '')}"]`
                        : previousView === 'category'
                            ? `[data-storage-open-category="${CSS.escape(selectedStorageCategoryKey || '')}"]`
                            : '[data-storage-open-programs]';
                    render(focusSelector);
                });
            });
            overlay.querySelectorAll('[data-storage-open-programs]').forEach(btn => {
                btn.addEventListener('click', () => {
                    storageView = 'programs';
                    storageProgramQuery = '';
                    pendingUninstallId = '';
                    postToHost?.({ action: 'requestStoragePrograms' });
                    render('[data-storage-program-search]');
                });
            });
            overlay.querySelectorAll('[data-storage-open-category]').forEach(btn => {
                btn.addEventListener('click', () => {
                    selectedStorageCategoryKey = btn.dataset.storageOpenCategory || '';
                    storageView = 'category';
                    render('[data-storage-detail-scroll]');
                });
            });
            overlay.querySelectorAll('[data-storage-root]').forEach(btn => {
                btn.addEventListener('click', () => {
                    selectedStorageRoot = btn.dataset.storageRoot || '';
                    selectedStorageProgramId = '';
                    overlay.querySelectorAll('[data-storage-root]').forEach(item => item.classList.toggle('active', item === btn));
                    if (storageView === 'overview') patchStorageOverview();
                    else if (storageView === 'programs') patchStorageProgramsList();
                    else if (storageView === 'category') patchStorageCategoryDetail();
                    btn.focus();
                });
            });
            if (overlay._doorpiStorageActionHandler)
                overlay.removeEventListener('click', overlay._doorpiStorageActionHandler);
            overlay._doorpiStorageActionHandler = event => {
                const programButton = event.target.closest?.('[data-storage-program]');
                if (programButton) {
                    storageView = 'programs';
                    toggleStorageProgramExpansion(overlay, programButton.dataset.storageProgram || '', true);
                    return;
                }
                const cancel = event.target.closest?.('[data-cancel-storage-program]');
                if (cancel) {
                    const id = cancel.dataset.cancelStorageProgram || selectedStorageProgramId;
                    storageView = 'programs';
                    toggleStorageProgramExpansion(overlay, id, false);
                    return;
                }
                const confirm = event.target.closest?.('[data-confirm-uninstall]');
                if (!confirm || confirm.disabled) return;
                const id = confirm.dataset.confirmUninstall || selectedStorageProgramId;
                if (!id) return;
                selectedStorageProgramId = id;
                if (storageUninstallerIsActive(id)) {
                    const list = overlay.querySelector('.dq-program-list');
                    const scrollTop = list?.scrollTop || 0;
                    confirm.focus({ preventScroll:true });
                    if (list) list.scrollTop = scrollTop;
                    postToHost?.({ action: 'returnToStorageUninstaller', programId: id });
                    return;
                }
                pendingUninstallId = '';
                uninstallStatus = { status: 'preparing', message: 'Solicitando a remoção ao Windows…', programId: id };
                const status = overlay.querySelector('.dq-storage-program-status');
                if (status) { status.hidden = false; status.textContent = uninstallStatus.message; }
                confirm.textContent = 'Solicitando…';
                confirm.disabled = true;
                postToHost?.({ action: 'uninstallStorageProgram', programId: id });
            };
            overlay.addEventListener('click', overlay._doorpiStorageActionHandler);
            overlay.querySelectorAll('[data-update-view]').forEach(btn => {
                btn.addEventListener('click', () => {
                    section = 'updates';
                    depth = 'content';
                    const nextView = btn.dataset.updateView || 'hub';
                    if (updateView === nextView) {
                        btn.focus();
                        return;
                    }
                    if (nextView === 'hub') { back(); return; }
                    updateView = nextView;
                    render(contentFocusFor('updates'));
                });
            });
            overlay.querySelectorAll('[data-connectivity-view]').forEach(btn => {
                btn.addEventListener('click', () => {
                    connectivityView = btn.dataset.connectivityView || 'hub';
                    depth = 'content';
                    if (connectivityView === 'bluetooth') postToHost?.({ action: 'requestBluetoothStatus' });
                    if (connectivityView === 'wifi') postToHost?.({ action: 'requestWifiStatus' });
                    render(contentFocusFor('connectivity'));
                });
            });
            overlay.querySelectorAll('[data-action]').forEach(btn => {
                btn.addEventListener('click', (event) => {
                    event.stopPropagation();
                    const action = btn.dataset.action;
                    if (action === 'check-doorpi') {
                        if (btn.dataset.busy === 'true') return;
                        const message = t('quickCheckingDoorpi');
                        doorpiStatus = { ...(doorpiStatus || {}), status: 'checking', message };
                        setBusyAction(btn, message);
                        postToHost?.({ action: 'checkSystemUpdates' });
                    }
                    else if (action === 'install-doorpi') postToHost?.({ action: 'startSystemUpdate' });
                    else if (action === 'check-windows') {
                        if (btn.dataset.busy === 'true') return;
                        const message = t('quickCheckingWindows');
                        windowsStatus = { ...(windowsStatus || {}), status: 'checking', message };
                        setBusyAction(btn, message);
                        postToHost?.({ action: 'checkWindowsUpdates' });
                    }
                    else if (action === 'install-windows') postToHost?.({ action: 'startWindowsUpdateInstall' });
                    else if (action === 'open-windows-update') { close(); postToHost?.({ action: 'openWindowsUpdateSettings' }); }
                    else if (action === 'open-gpu-updater') { postToHost?.({ action: 'openGpuUpdater', updaterId: btn.dataset.updaterId || '' }); }
                    else if (action === 'add-gpu-updater') postToHost?.({ action: 'addGpuUpdater' });
                    else if (action === 'remove-gpu-updater') postToHost?.({ action: 'removeGpuUpdater', updaterId: btn.dataset.updaterId || '' });
                    else if (action === 'refresh-storage') postToHost?.({ action: 'requestStorageStatus', forceRefresh: true });
                    else if (action === 'refresh-programs') postToHost?.({ action: 'requestStoragePrograms' });
                    else if (action === 'restart') postToHost?.({ action: 'restartSystem' });
                    else if (action === 'suspend') postToHost?.({ action: 'suspendSystem' });
                    else if (action === 'shutdown') postToHost?.({ action: 'shutdownSystem' });
                    else if (action === 'exit') postToHost?.({ action: 'exitApp' });
                    else if (action === 'open-users') {
                        window._doorpiUserPickerReturnToQuickPanel = true;
                        close();
                        postToHost?.({ action: 'requestUsers' });
                    }
                    else if (action === 'enter-desktop') {
                        close();
                        if (typeof window.showDesktopWarning === 'function') {
                            window.showDesktopWarning('desktop', () => postToHost?.({ action: 'enterDesktopMode' }));
                        } else {
                            postToHost?.({ action: 'enterDesktopMode' });
                        }
                    }
                    else if (action === 'open-settings') openNavSettings();
                });
            });
        }

        function open(initialSection = null) {
            if (!canOpen()) return;
            const requestedSection = ['updates', 'storage', 'sound', 'connectivity', 'power'].includes(initialSection)
                ? initialSection
                : null;
            section = requestedSection;
            updateView = 'hub';
            connectivityView = 'hub';
            depth = requestedSection ? 'content' : 'menu';
            const overlay = ensure();
            overlay.classList.remove('has-opened');
            overlay.classList.add('visible');
            overlay.style.display = 'flex';
            document.body.classList.remove('quick-menu-unavailable');
            document.body.classList.add('quick-panel-open');
            render(requestedSection ? contentFocusFor(requestedSection) : '.dq-menu-btn');
            requestSectionStatusAfterPaint(requestedSection);
        }

        function openMenu(focusSection) {
            if (!canOpen()) return;
            section = null;
            updateView = 'hub';
            connectivityView = 'hub';
            depth = 'menu';
            const overlay = ensure();
            overlay.classList.add('visible', 'has-opened');
            overlay.style.display = 'flex';
            document.body.classList.remove('quick-menu-unavailable');
            document.body.classList.add('quick-panel-open');
            render(typeof focusSection === 'string' ? `.dq-menu-btn[data-section="${CSS.escape(focusSection)}"]` : '.dq-menu-btn');
        }

        function toggle() {
            if (api.isOpen()) close();
            else open();
        }

        function close() {
            if (section === 'connectivity' && bluetoothStatus?.discovering)
                postToHost?.({ action: 'stopBluetoothDiscovery' });
            if (section === 'sound') window.DoorpiSoundUI?.closeDrawer?.('quick');
            if (document.querySelector('.context-menu.visible')) window._ctxMenuClose?.();
            const overlay = document.getElementById('doorpiQuickPanel');
            if (overlay) {
                overlay.classList.remove('visible');
                overlay.style.display = 'none';
            }
            document.body.classList.remove('quick-panel-open');
            window.updateDoorpiQuickMenuAvailability?.();
            window.focusFeaturedCard?.();
        }

        function back() {
            if (section === 'updates' && updateView !== 'hub') {
                const previous = updateView;
                updateView = 'hub';
                render(`[data-update-view="${previous}"]`);
                return true;
            }
            if (section === 'storage' && storageView === 'program-detail') {
                storageView = 'programs';
                render(`[data-storage-program="${CSS.escape(selectedStorageProgramId || '')}"]`);
                return true;
            }
            if (section === 'storage' && storageView === 'category') {
                storageView = 'overview';
                render(`[data-storage-open-category="${CSS.escape(selectedStorageCategoryKey || '')}"]`);
                return true;
            }
            if (section === 'storage' && storageView === 'programs') {
                storageView = 'overview';
                pendingUninstallId = '';
                render('[data-storage-open-programs]');
                return true;
            }
            if (section === 'storage' && pendingUninstallId) {
                const id = pendingUninstallId;
                pendingUninstallId = '';
                render(`[data-uninstall-program="${CSS.escape(id)}"]`);
                return true;
            }
            if (section === 'sound') {
                const soundFocusSelector = window.DoorpiSoundUI?.back?.('quick');
                if (soundFocusSelector) {
                    if (typeof soundFocusSelector === 'string') render(soundFocusSelector);
                    return true;
                }
            }
            if (section === 'connectivity' && connectivityView === 'bluetooth' && bluetoothStatus?.pairingPrompt) {
                postToHost?.({ action: 'respondBluetoothPairing', accepted: false, pin: '' });
                return true;
            }
            if (section === 'connectivity' && connectivityView === 'bluetooth' && window.DoorpiBluetoothUI?.back?.('quick')) {
                render('.bt-device-card');
                return true;
            }
            if (section === 'connectivity' && connectivityView === 'wifi' && window.DoorpiWifiUI?.back?.('quick')) {
                render('.wifi-network-card');
                return true;
            }
            if (section === 'connectivity' && connectivityView !== 'hub') {
                connectivityView = 'hub';
                depth = 'content';
                render('.dq-card');
                return true;
            }
            if (depth === 'content') {
                depth = 'menu';
                const focusSelector = section ? `.dq-menu-btn[data-section="${section}"]` : '.dq-menu-btn';
                if (section === 'sound') window.DoorpiSoundUI?.closeDrawer?.('quick');
                section = null;
                updateView = 'hub';
                render(focusSelector);
                return true;
            }
            close();
            return true;
        }

        function handleDirection(direction) {
            if (!api.isOpen()) return false;
            if (document.querySelector('.context-menu.visible')) return false;
            if (window.DoorpiScreenshotGallery?.viewerOpen?.()) {
                window.DoorpiScreenshotGallery.moveViewer?.(direction);
                return true;
            }
            const active = document.activeElement;
            const sidebar = active?.closest?.('#doorpiQuickPanel .dq-sidebar');
            if (sidebar && active.matches('.dq-menu-btn')) {
                if (direction === 'UP' || direction === 'DOWN') {
                    const rows = [...sidebar.querySelectorAll('.dq-menu-btn')];
                    rows[rows.indexOf(active) + (direction === 'DOWN' ? 1 : -1)]?.focus();
                    return true;
                }
                if (direction === 'RIGHT') {
                    enterSection(active.dataset.section);
                    return true;
                }
            }
            if (section === 'screenshots') return window.DoorpiScreenshotGallery?.moveGalleryFocus?.(direction) === true;
            if (section === 'sound' && window.DoorpiSoundUI?.handleDirection?.('quick', direction)) return true;
            if (section === 'updates' && active?.matches('.dq-release-notes') && (direction === 'DOWN' || direction === 'UP')) {
                const down = direction === 'DOWN';
                if (down ? active.scrollTop + active.clientHeight < active.scrollHeight - 1 : active.scrollTop > 1) {
                    active.scrollTop += (down ? 1 : -1) * Math.max(64, active.clientHeight * .55);
                    return true;
                }
            }
            if (section === 'storage' && direction === 'UP' && active?.matches?.('[data-confirm-uninstall]')) {
                document.querySelector(`#doorpiQuickPanel [data-storage-program="${CSS.escape(selectedStorageProgramId || '')}"]`)?.focus();
                return true;
            }
            if (section === 'storage' && storageView === 'programs') {
                const panel = document.querySelector('#doorpiQuickPanel .dq-storage-programs-page');
                const search = panel?.querySelector('[data-storage-program-search]');
                if (search && active === search) {
                    if (direction === 'DOWN') panel.querySelector('.dq-program-main')?.focus();
                    else if (direction === 'UP') (panel.querySelector('.dq-drive-tab.active') || panel.querySelector('.dq-storage-back'))?.focus();
                    else return false;
                    return true;
                }
                if (direction === 'DOWN' && active?.closest('.dq-storage-level-toolbar')) {
                    search?.focus();
                    return true;
                }
            }
            if (section === 'storage' && storageView === 'category') {
                const panel = document.getElementById('doorpiQuickPanel');
                const list = panel?.querySelector('[data-storage-detail-scroll]');
                if (active === list && (direction === 'UP' || direction === 'DOWN')) {
                    if (direction === 'UP' && list.scrollTop <= 1) {
                        panel.querySelector('.dq-storage-back')?.focus();
                    } else {
                        const amount = Math.max(96, Math.round(list.clientHeight * .24));
                        list.scrollTop += direction === 'DOWN' ? amount : -amount;
                    }
                    return true;
                }
                if ((active?.classList?.contains('dq-storage-back') || active?.classList?.contains('dq-drive-tab')) && direction === 'DOWN') {
                    list?.focus();
                    return true;
                }
            }
            if (section === 'storage' && active?.closest?.('.dq-storage-vertical-list')) {
                const list = active.closest('.dq-storage-vertical-list');
                const items = Array.from(list.querySelectorAll('button:not([disabled])'));
                const index = items.indexOf(active);
                if (index >= 0 && (direction === 'UP' || direction === 'DOWN')) {
                    const target = items[index + (direction === 'DOWN' ? 1 : -1)];
                    if (target) target.focus();
                    else if (direction === 'UP') {
                        const content = list.closest('.dq-content');
                        (content?.querySelector('[data-storage-program-search]') || content?.querySelector('.dq-storage-back'))?.focus();
                    }
                    return true;
                }
            }
            if (section === 'storage' && storageView === 'overview') {
                const panel = document.getElementById('doorpiQuickPanel');
                const refresh = panel?.querySelector('[data-action="refresh-storage"]');
                const drives = Array.from(panel?.querySelectorAll('.dq-drive-tab') || []);
                const activeDrive = panel?.querySelector('.dq-drive-tab.active');
                const firstCategory = panel?.querySelector('.dq-storage-console-row');
                const focusDrive = target => {
                    if (!target) return;
                    target.focus();
                    requestAnimationFrame(() => target.scrollIntoView?.({ block:'nearest', inline:'nearest' }));
                };
                const driveIndex = drives.indexOf(active);
                if (driveIndex >= 0 && direction === 'LEFT') {
                    focusDrive(drives[driveIndex - 1]);
                    return true;
                }
                if (driveIndex >= 0 && direction === 'RIGHT') {
                    const nextDrive = drives[driveIndex + 1];
                    if (nextDrive) focusDrive(nextDrive);
                    else refresh?.focus();
                    return true;
                }
                if (driveIndex >= 0 && direction === 'DOWN') {
                    firstCategory?.focus();
                    return true;
                }
                if (active === refresh && direction === 'UP') {
                    activeDrive?.focus();
                    return true;
                }
                if (active === refresh && direction === 'LEFT') {
                    (drives[drives.length - 1] || activeDrive)?.focus();
                    return true;
                }
                if (active === refresh && direction === 'DOWN') {
                    firstCategory?.focus();
                    return true;
                }
            }
            if (section === 'storage' && active?.closest?.('.dq-storage-console-list')) {
                const list = active.closest('.dq-storage-console-list');
                const items = Array.from(list.querySelectorAll('.dq-storage-console-row'));
                const index = items.indexOf(active);
                if (index >= 0 && direction === 'UP') (items[index - 1] || document.querySelector('#doorpiQuickPanel [data-action="refresh-storage"]') || document.querySelector('#doorpiQuickPanel .dq-drive-tab.active'))?.focus();
                else if (index >= 0 && direction === 'DOWN') (items[index + 1] || document.querySelector('#doorpiQuickPanel .dq-storage-remove-programs'))?.focus();
                else return false;
                return true;
            }
            if (section === 'storage' && active?.classList?.contains('dq-storage-remove-programs') && direction === 'UP') {
                const rows = Array.from(document.querySelectorAll('#doorpiQuickPanel .dq-storage-console-row'));
                rows[rows.length - 1]?.focus();
                return true;
            }
            if (section === 'storage' && active?.closest?.('.dq-storage-program-manager')) {
                const manager = active.closest('.dq-storage-program-manager');
                const list = manager.querySelector('.dq-program-list');
                const programs = Array.from(list?.querySelectorAll('.dq-program-main') || []);
                const cancel = manager.querySelector('[data-cancel-storage-program]');
                const confirm = manager.querySelector('[data-confirm-uninstall]');
                const selectedProgram = manager.querySelector(`[data-storage-program="${CSS.escape(selectedStorageProgramId || '')}"]`) || programs[0];
                const programIndex = programs.indexOf(active);
                if (programIndex >= 0 && (direction === 'UP' || direction === 'DOWN')) {
                    programs[programIndex + (direction === 'DOWN' ? 1 : -1)]?.focus();
                    return true;
                }
                if (programIndex >= 0 && direction === 'RIGHT') {
                    (cancel || confirm)?.focus();
                    return true;
                }
                if (active === cancel) {
                    if (direction === 'RIGHT') confirm?.focus();
                    else if (direction === 'LEFT' || direction === 'UP' || direction === 'DOWN') selectedProgram?.focus();
                    return true;
                }
                if (active === confirm) {
                    if (direction === 'LEFT') cancel?.focus();
                    else if (direction === 'UP' || direction === 'DOWN') selectedProgram?.focus();
                    return true;
                }
            }
            if (active?.closest?.('#doorpiQuickPanel .dq-content')) {
                if (direction === 'LEFT') {
                    if (hasContentTargetToLeft(active)) return false;
                    depth = 'menu';
                    const sidebarTarget = document.querySelector(
                        `#doorpiQuickPanel .dq-menu-btn[data-section="${section}"]`);
                    sidebarTarget?.focus();
                    return true;
                }
                if (direction === 'RIGHT') {
                    const contentItems = getQuickPanelContentItems();
                    const target = findContentTargetToRight(active, contentItems) || contentItems[0];
                    target?.focus();
                    return true;
                }
            }
            return false;
        }

        function refreshQuickUpdateStatus(kind, status) {
            if (!api.isOpen()) return;
            const badge = document.querySelector('#doorpiQuickPanel [data-section="updates"] .dq-dot');
            if (badge) badge.hidden = !hasPendingQuickUpdates();
            if (section !== 'updates' || patchCheckingStatus(kind, status)) return;
            render(currentFocusSelector() || contentFocusFor(section));
        }

        const api = {
            open,
            openMenu,
            close,
            toggle,
            back,
            confirm() {
                if (!this.isOpen() || section !== 'sound') return false;
                return !!window.DoorpiSoundUI?.confirm?.('quick');
            },
            handleDirection,
            isOpen: () => {
                const overlay = document.getElementById('doorpiQuickPanel');
                return !!(overlay?.classList.contains('visible'));
            },
            setDoorpiUpdateStatus(status) {
                doorpiStatus = status;
                refreshQuickUpdateStatus('doorpi', status);
            },
            setWindowsUpdateStatus(status) {
                windowsStatus = status;
                refreshQuickUpdateStatus('windows', status);
            },
            setGpuUpdateStatus(status) {
                gpuStatus = status;
                refreshQuickUpdateStatus('gpu', status);
            },
            setBluetoothStatus(status) {
                bluetoothStatus = { ...(bluetoothStatus || {}), ...(status || {}) };
                if (this.isOpen() && section === 'connectivity') {
                    const op = bluetoothStatus.operation || '';
                    scheduleBluetoothContentPatch(op === 'pairing' || op === 'removing' || !!bluetoothStatus.pairingPrompt);
                }
            },
            setWifiStatus(status) {
                wifiStatus = { ...(wifiStatus || {}), ...(status || {}) };
                if (this.isOpen() && section === 'connectivity' && connectivityView === 'wifi') {
                    patchWifiContent();
                }
            },
            setSoundStatus(status) {
                soundStatus = { ...(soundStatus || {}), ...(status || {}) };
                if (this.isOpen() && section === 'sound') {
                    patchSoundContent();
                }
            },
            setStorageStatus(status) {
                storageStatus = status || null;
                if (this.isOpen() && section === 'storage') {
                    const patched = storageView === 'overview'
                        ? patchStorageOverview()
                        : storageView === 'category'
                            ? patchStorageCategoryDetail()
                            : true;
                    if (!patched) render('.dq-drive-tab.active');
                }
            },
            setStoragePrograms(status) {
                const focusSelector = currentFocusSelector();
                storagePrograms = status || { programs: [] };
                if (this.isOpen() && section === 'storage') {
                    if (storageView === 'programs' && patchStorageProgramsList()) return;
                    if (storageView === 'program-detail') render(focusSelector || '.dq-drive-tab.active');
                }
            },
            setStorageUninstallStatus(status) {
                uninstallStatus = status || null;
                if (this.isOpen() && section === 'storage') {
                    const detailStatus = document.querySelector('#doorpiQuickPanel .dq-storage-program-status');
                    if (detailStatus && (!status?.programId || status.programId === selectedStorageProgramId)) {
                        detailStatus.hidden = !status?.message;
                        detailStatus.textContent = status?.message || '';
                    }
                    const action = status?.programId
                        ? document.querySelector(`#doorpiQuickPanel [data-confirm-uninstall="${CSS.escape(status.programId)}"]`)
                        : null;
                    if (action) {
                        const phase = status?.status || '';
                        const active = phase === 'started';
                        const processing = phase === 'preparing' || phase === 'direct';
                        const canUninstall = action.dataset.canUninstall !== 'false';
                        action.disabled = processing || !canUninstall;
                        action.textContent = active
                            ? 'Retornar'
                            : phase === 'direct'
                                ? 'Remoção solicitada'
                                : phase === 'preparing'
                                    ? 'Solicitando…'
                                    : (canUninstall ? 'Desinstalar' : 'Indisponível');
                        const note = action.closest('.dq-program-inline-detail')?.querySelector('.dq-program-inline-note');
                        if (note && active) note.textContent = 'Use Retornar para trazer o desinstalador novamente ao primeiro plano.';
                        else if (note && phase === 'direct') note.textContent = 'O Windows recebeu a solicitação diretamente; nenhuma ferramenta externa precisa ser controlada.';
                        if (active) {
                            const list = action.closest('.dq-program-list');
                            const scrollTop = list?.scrollTop || 0;
                            requestAnimationFrame(() => {
                                action.focus({ preventScroll:true });
                                if (list) list.scrollTop = scrollTop;
                            });
                        }
                    }
                }
            },
            focusStorageUninstallerReturn(programId) {
                if (!this.isOpen() || section !== 'storage' || !programId) return false;
                const action = document.querySelector(`#doorpiQuickPanel [data-confirm-uninstall="${CSS.escape(programId)}"]`);
                if (!action) return false;
                const list = action.closest('.dq-program-list');
                const scrollTop = list?.scrollTop || 0;
                action.focus({ preventScroll:true });
                if (list) list.scrollTop = scrollTop;
                return document.activeElement === action;
            }
        };
        return api;
    })();

    window.openExtensionsManager = async function () {
        if (window.isDoorpiSessionTransitionActive?.()) return;
        const profileId = String(window._doorpiCurrentUserId || '');
        const transitionVersion = _doorpiSessionTransitionVersion;
        // Complete the menu's opening before replacing its content. A fixed delay
        // raced its own render on slower machines and could lose the destination.
        if (!window.isNavMenuOpen) {
            if (typeof window.openNavMenu === 'function') {
                await window.openNavMenu(2);
            }
        }
        if (profileId !== String(window._doorpiCurrentUserId || '') ||
            transitionVersion !== _doorpiSessionTransitionVersion || window.isDoorpiSessionTransitionActive?.()) return;
        window._navMenuOpenExtensions?.();
    };

    window.openCreateUserDialog = openCreateUserDialog;

    // Handler global para atualizar extensões
    window._doorpiUpdateExtension = function (extId) {
        // 1. Altera o texto de Status global
        const statusEl = document.getElementById('navExtensionStatus');
        if (statusEl) {
            statusEl.textContent = typeof t === 'function' ? t('extDownloadingUpdate') : "Baixando atualização...";
            statusEl.className = 'nav-ext-status';
        }

        // 2. Altera visualmente o botão específico que foi clicado
        const btn = document.querySelector(`.nav-ext-btn.primary[data-id="${extId}"]`);
        if (btn) {
            btn.textContent = typeof t === 'function' ? t('extUpdatingBtn') : "Atualizando...";
            btn.style.opacity = "0.5";
            btn.style.pointerEvents = "none";
        }

        // 3. Pede pro C# fazer a atualização
        postToHost({ action: 'updateExtension', id: extId });
    };
    // Handler global para remover extensões
    window._doorpiDeleteExtension = function (extId) {
        postToHost({ action: 'deleteExtension', id: extId });
        setTimeout(() => { postToHost({ action: 'requestExtensions' }); }, 500);
    };


    window.openExtensionsManager = openExtensionsManager;
    window.openCreateUserDialog = openCreateUserDialog;

    let _emulatorDiscSelection = null;

    function _escapeDiscSelectorText(value) {
        return String(value ?? '')
            .replaceAll('&', '&amp;')
            .replaceAll('<', '&lt;')
            .replaceAll('>', '&gt;')
            .replaceAll('"', '&quot;')
            .replaceAll("'", '&#39;');
    }

    window.closeEmulatorDiscSelector = function (restoreFocus = true) {
        const overlay = document.getElementById('emulatorDiscSelector');
        const previousFocus = _emulatorDiscSelection?.previousFocus;
        overlay?.remove();
        _emulatorDiscSelection = null;
        if (restoreFocus && previousFocus?.isConnected) {
            requestAnimationFrame(() => previousFocus.focus({ preventScroll: true }));
        }
    };

    window.isEmulatorDiscSelectorOpen = function () {
        return document.getElementById('emulatorDiscSelector') != null;
    };

    window.openEmulatorDiscSelector = function (item, onSelect) {
        const discPaths = Array.isArray(item?.emulatorDiscPaths)
            ? item.emulatorDiscPaths.filter(Boolean)
            : [];
        if (discPaths.length < 2) return false;

        window.closeEmulatorDiscSelector(false);
        const previousFocus = document.activeElement;
        const overlay = document.createElement('div');
        overlay.id = 'emulatorDiscSelector';
        overlay.className = 'doorpi-manager-overlay';
        overlay.style.cssText = 'position:fixed;inset:0;z-index:10050;display:flex;align-items:center;justify-content:center;background:rgba(5,7,17,.82);backdrop-filter:blur(14px);padding:36px;';
        const artwork = item.staticVertical || item.vertical || '';
        overlay.innerHTML = `
            <section role="dialog" aria-modal="true" aria-labelledby="emulatorDiscSelectorTitle" style="width:min(760px,92vw);max-height:min(760px,88vh);display:grid;grid-template-columns:${artwork ? '190px minmax(0,1fr)' : 'minmax(0,1fr)'};gap:28px;padding:28px;border:1px solid rgba(255,255,255,.18);border-radius:18px;background:linear-gradient(145deg,rgba(34,39,59,.98),rgba(15,19,34,.98));box-shadow:0 28px 80px rgba(0,0,0,.5);color:#fff;">
                ${artwork ? `<img src="${_escapeDiscSelectorText(artwork)}" alt="" style="width:190px;aspect-ratio:2/3;object-fit:cover;border-radius:12px;background:rgba(255,255,255,.06);">` : ''}
                <div style="min-width:0;display:flex;flex-direction:column;">
                    <div style="font-size:14px;letter-spacing:.09em;text-transform:uppercase;color:rgba(255,255,255,.6);">Selecione o disco</div>
                    <h2 id="emulatorDiscSelectorTitle" style="margin:7px 0 6px;font-size:28px;line-height:1.15;overflow:hidden;text-overflow:ellipsis;white-space:nowrap;">${_escapeDiscSelectorText(item.name || 'Jogo')}</h2>
                    <p style="margin:0 0 20px;color:rgba(255,255,255,.66);">Qual disco deseja iniciar?</p>
                    <div style="display:flex;flex-direction:column;gap:10px;overflow-y:auto;padding:3px;">
                        ${discPaths.map((path, index) => {
                            const fileName = String(path).split(/[\\/]/).pop() || path;
                            return `<button type="button" class="emulator-disc-option" data-disc-index="${index}" tabindex="0" style="display:flex;align-items:center;gap:16px;width:100%;padding:14px 16px;border:1px solid rgba(255,255,255,.18);border-radius:10px;background:rgba(255,255,255,.055);color:#fff;text-align:left;cursor:pointer;">
                                <strong style="flex:0 0 auto;font-size:16px;">Disco ${index + 1}</strong>
                                <span title="${_escapeDiscSelectorText(fileName)}" style="min-width:0;overflow:hidden;text-overflow:ellipsis;white-space:nowrap;color:rgba(255,255,255,.58);font-size:13px;">${_escapeDiscSelectorText(fileName)}</span>
                            </button>`;
                        }).join('')}
                    </div>
                    <button type="button" id="emulatorDiscSelectorCancel" tabindex="0" data-gamepad-hint="cancel" style="align-self:flex-end;margin-top:20px;padding:10px 18px;border:0;border-bottom:2px solid rgba(255,255,255,.3);background:transparent;color:#fff;font-weight:700;cursor:pointer;">Voltar</button>
                </div>
            </section>`;

        document.body.appendChild(overlay);
        _emulatorDiscSelection = { previousFocus, onSelect, discPaths };
        overlay.querySelectorAll('.emulator-disc-option').forEach(button => {
            button.addEventListener('click', () => {
                const index = Number(button.dataset.discIndex || 0);
                const selectedPath = discPaths[index];
                const callback = _emulatorDiscSelection?.onSelect;
                window.closeEmulatorDiscSelector(false);
                callback?.(selectedPath);
            });
        });
        overlay.querySelector('#emulatorDiscSelectorCancel')?.addEventListener('click', () => window.closeEmulatorDiscSelector(true));
        overlay.addEventListener('keydown', event => {
            if (event.key !== 'Escape' && event.key !== 'Backspace' && event.key !== 'BrowserBack') return;
            event.preventDefault();
            event.stopImmediatePropagation();
            window.closeEmulatorDiscSelector(true);
            window.DoorpiUiSound?.play('back');
        });
        overlay.addEventListener('pointerdown', event => {
            if (event.target === overlay) window.closeEmulatorDiscSelector(true);
        });
        requestAnimationFrame(() => overlay.querySelector('.emulator-disc-option')?.focus());
        window.refreshDoorpiGamepadHints?.();
        return true;
    };

    window.isDoorpiOverlayOpen = function () {
        return Array.from(document.querySelectorAll('.doorpi-user-overlay, .doorpi-manager-overlay, .doorpi-pin-panel, .doorpi-update-prompt.is-visible, .profile-sync-overlay'))
            .some(el => el.style.display !== 'none' && el.offsetWidth > 0 && el.offsetHeight > 0);
    };

    document.addEventListener('focusin', (e) => {
        if (window.isSessionConflictPopupOpen?.()) {
            const conflictOverlay = document.getElementById('sessionConflictOverlay');
            if (conflictOverlay && !conflictOverlay.contains(e.target)) {
                e.stopImmediatePropagation();
                queueMicrotask(() => document.getElementById('sessionConflictClose')?.focus());
            }
            return;
        }
        const executionOverlay = document.getElementById('gameLaunchOverlay');
        if (executionOverlay?.classList.contains('visible') &&
            executionOverlay.classList.contains('execution-lock-visible')) {
            if (!executionOverlay.contains(e.target)) {
                e.stopImmediatePropagation();
                queueMicrotask(() => GameLaunchOverlay.focusExecutionLockActions?.());
            }
            return;
        }
        if (e.target?.closest?.('.vkb-overlay, .doorpi-vkb-overlay, .context-menu.visible')) return;
        if (window.isDoorpiOverlayOpen && window.isDoorpiOverlayOpen()) {
            const overlays = Array.from(document.querySelectorAll('.doorpi-user-overlay, .doorpi-manager-overlay, .doorpi-pin-panel, .doorpi-update-prompt.is-visible, .profile-sync-overlay'))
                .filter(el => el.style.display !== 'none' && el.offsetWidth > 0 && el.offsetHeight > 0);
            const topOverlay = overlays.at(-1);

            if (topOverlay && !topOverlay.contains(e.target)) {
                const focusable = topOverlay.querySelector('button, input, select,[tabindex="0"]');
                if (focusable) {
                    focusable.focus();
                }
            }
        }
    });

    window.getDoorpiOverlayItems = function () {
        const overlays = Array.from(document.querySelectorAll('.doorpi-user-overlay, .doorpi-manager-overlay, .doorpi-pin-panel, .profile-sync-overlay'))
            .filter(el => el.style.display !== 'none' && el.offsetWidth > 0 && el.offsetHeight > 0);
        const top = overlays.at(-1);
        if (!top) return [];
        return Array.from(top.querySelectorAll('button, input, select, [tabindex="0"]'))
            .filter(el => !el.disabled && el.offsetWidth > 0 && el.offsetHeight > 0);
    };

    window.closeDoorpiTopOverlay = function (force = false) {
        const overlays = Array.from(document.querySelectorAll('.doorpi-user-overlay, .doorpi-manager-overlay, .doorpi-pin-panel, .profile-sync-overlay'))
            .filter(el => el.style.display !== 'none' && el.offsetWidth > 0 && el.offsetHeight > 0);
        const top = overlays.at(-1);
        if (top?.id === 'doorpiUserSwitchLogout' && window.isDoorpiHomeEntryRecoveryOpen?.()) {
            const profiles = top.querySelector('[data-recovery-action="profiles"]');
            if (profiles) profiles.click();
            else top.querySelector('.logout-recovery-actions button')?.focus();
            return;
        }
        if (top?.id === 'emulatorDiscSelector') {
            window.closeEmulatorDiscSelector(true);
            return;
        }
        if (!force && top?.dataset.required === 'true') return;
        if (top) {
            if (top.classList.contains('profile-sync-overlay')) {
                window.DoorpiProfileSync?.close?.();
                return;
            }
            if (top.id === 'doorpiQuickPanel' && window.DoorpiQuickPanel?.back && !force) {
                window.DoorpiQuickPanel.back();
                return;
            }
            if (top.id === 'doorpiQuickPanel' && window.DoorpiQuickPanel?.close) {
                window.DoorpiQuickPanel.close();
                return;
            }
            top.style.display = 'none';
            if (top.id === 'doorpiUserPicker') {
                document.body.classList.remove('user-picker-open');
                window.DoorpiIntro?.finishHandoff?.();
            }
        }
    };

    document.addEventListener('click', (e) => {
        const input = e.target.closest?.('input[type="text"], input:not([type]), textarea');
        if (!input) return;
        if (window._vkbIsOpen) return;
        if (input.closest('.doorpi-manager-overlay, .doorpi-user-overlay, .edit-modal-overlay, .artwork-wizard-overlay, #addGameContainer, #setupContainer, .nav-profile-dashboard')) {
            input.removeAttribute('readonly');
            if (!window._doorpiShouldOpenVkbFromEvent?.(e)) return;
            window._vkbOpen?.(input);
        }
    }, true);

    /* Seção: Overlay de Loading */
    function showGlobalLoading(titleText, subtitleText) {
        window.isGlobalLoading = true;
        window.updateNavHint?.();
        let overlay = document.getElementById('globalLoadingOverlay');

        if (!overlay) {
            overlay = document.createElement('div');
            overlay.id = 'globalLoadingOverlay';
            overlay.className = 'global-loading-overlay';
            document.querySelector('.modal-content-area').appendChild(overlay);
        }

        const libs = SCAN_LIBS.map((k, i) => `<div class="vb-lib ${i === 0 ? 'scanning' : ''}">${t('scanLibLabels.' + k)}</div>`).join('');

        overlay.innerHTML = `
            <div class="vb-wrap">
                <div class="vb-scanline"></div>
                <div class="vb-ghost-grid">${'<div class="vb-ghost-tile"></div>'.repeat(15)}</div>
                <div class="vb-center">
                    <div class="vb-ring-wrap">
                        <div class="vb-ring outer"></div>
                        <div class="vb-ring inner"></div>
                        <div class="vb-ring core"></div>
                        <div class="vb-ring-dot"></div>
                    </div>
                    <div class="vb-text">
                        <div class="vb-title">${titleText || t('detectingLibrary')}</div>
                        <div class="vb-subtitle">${subtitleText || t('readingApps')}</div>
                        <div class="vb-dots"><span></span><span></span><span></span></div>
                        <div class="vb-libs" id="vbLibsGlobal">${libs}</div>
                    </div>
                </div>
                <div class="vb-progress"><div class="vb-progress-fill"></div></div>
            </div>`;

        overlay.style.display = 'flex';

        if (overlay._iv) clearInterval(overlay._iv);
        let cur = 0;
        const libEls = overlay.querySelectorAll('#vbLibsGlobal .vb-lib');
        overlay._iv = setInterval(() => {
            if (overlay.style.display === 'none') { clearInterval(overlay._iv); return; }
            libEls.forEach(l => l.classList.remove('scanning'));
            if (libEls[cur]) libEls[cur].classList.add('scanning');
            cur = (cur + 1) % libEls.length;
        }, 700);
    }

    function hideGlobalLoading() {
        window.isGlobalLoading = false;
        const overlay = document.getElementById('globalLoadingOverlay');
        if (overlay) {
            overlay.style.display = 'none';
            if (overlay._iv) clearInterval(overlay._iv);
        }
        window.updateNavHint?.();

        setTimeout(() => {
            if (!window.isModalOpen && !window.isSetupOpen && !window._vkbIsOpen && !window.isDoorpiOverlayOpen?.()) {
                const currentTab = (typeof window.getCurrentHomeTab === 'function') ? window.getCurrentHomeTab() : 'games';
                const grid = document.getElementById(currentTab === 'media' ? 'mediaGrid' : 'gameGrid');
                if (grid) {
                    window.syncFeaturedCardArt?.(grid);
                    const target = grid.querySelector('.card.featured') || grid.querySelector('.card:not(.add-card)') || grid.querySelector('.card.add-card');
                    if (target) target.focus();
                }
            }
        }, 80);
    }

    /* Seção: Utilitários de atualização de imagens */
    function updateToLocalFile(gameId, imageType, newUrl) {
        const safeId = gameId.replace(/\\/g, '\\\\');
        const card = document.querySelector(`.card[data-game-id="${safeId}"]`)
            ?? document.querySelector(`.card[data-app-id="${safeId}"]`);
        if (!card) return;
        const keyMap = { GridStatic: 'staticVertical', HorizontalStatic: 'staticHorizontal', HeroStatic: 'staticHero', LogoStatic: 'staticLogo' };
        const key = keyMap[imageType];
        if (!key) return;

        card.dataset[key] = newUrl;
        const img = card.querySelector('img');
        const isFeatured = card.classList.contains('featured');

        if (img && document.activeElement !== card && !card.matches(':hover')) {
            if ((isFeatured && key === 'staticHorizontal') || (!isFeatured && key === 'staticVertical')) {
                img.src = newUrl;
                img.style.opacity = '1';
            }
        }
        if ((key === 'staticHorizontal' || key === 'staticVertical') && document.activeElement !== card && !card.matches(':hover')) {
            window.syncFeaturedCardArt?.(card.closest('#gameGrid, #mediaGrid') || document);
        }
        if (isFeatured && key === 'staticHero') switchHeroBackground(newUrl, card.dataset.staticLogo || card.dataset.logo);
    }

    const _TAB_MAP = { 'apps': 0, 'media-apps': 1, 'stores': 2, 'emulators': 3, 'folders': 4 };
    const _VIEW_MAP = { 'apps': 'view-apps', 'media-apps': 'view-media-apps', 'stores': 'view-stores', 'emulators': 'view-emulators', 'folders': 'view-folders' };
    let _pendingAddModalContentFocus = '';
    let _addModalUserInteracted = false;

    function focusAddModalContent(tabId, options = {}) {
        if (!isModalOpen) return false;
        const modal = document.getElementById('addGameContainer');
        // A abertura pode posicionar o foco uma única vez. Depois que o usuário ou
        // a navegação por controle já entrou no modal, uma resposta de cache nunca
        // pode roubar esse foco e mandá-lo para o primeiro card.
        if (modal?.contains(document.activeElement)) {
            _pendingAddModalContentFocus = '';
            return false;
        }
        const activeView = document.querySelector('.view-section.active')?.id;
        const allowFallback = options.allowFallback === true;
        const scrollBehavior = options.behavior || 'instant';
        let target = null;

        if (tabId === 'apps' && activeView === 'view-apps') {
            target = document.querySelector('#appList .app-item:not(.already-added)');
            if (!target && allowFallback) {
                target = document.querySelector('.filter-bar .filter-btn.active')
                    || document.querySelector('.filter-bar .filter-btn')
                    || document.querySelector('#view-apps .action-buttons button');
            }
        } else if (tabId === 'media-apps' && activeView === 'view-media-apps') {
            if (document.getElementById('subview-web')?.classList.contains('active')) {
                target = document.getElementById('webAppNameInput')
                    || document.getElementById('webAppUrlInput')
                    || document.querySelector('#mediaAppSubtabs .subtab.active');
            } else {
                target = document.querySelector('#appListMedia .app-item:not(.already-added)')
                    || document.getElementById('btnSearchMedia')
                    || document.querySelector('#mediaAppSubtabs .subtab.active');
            }
        } else if (tabId === 'stores' && activeView === 'view-stores') {
            target = document.querySelector('#storeInstallList .store-install-card:not(.installed):not([aria-disabled="true"])')
                || document.querySelector('#view-stores .action-buttons button');
        } else if (tabId === 'emulators' && activeView === 'view-emulators') {
            target = document.querySelector('#view-emulators .emulator-nav:not(:disabled)');
        } else if (tabId === 'folders' && activeView === 'view-folders') {
            target = document.querySelector('#folderList .icon-btn')
                || document.getElementById('btnScanFolder')
                || document.querySelector('#view-folders .action-buttons button');
        }

        if (!target) return false;
        target.focus({ preventScroll: true });
        target.scrollIntoView?.({ behavior: scrollBehavior, block: 'nearest', inline: 'nearest' });
        _pendingAddModalContentFocus = '';
        return true;
    }

    function resetAddModalScrollPosition() {
        ['appList', 'appListMedia', 'storeInstallList', 'folderList', 'emulatorViewContent'].forEach(id => {
            const el = document.getElementById(id);
            if (!el) return;
            el.scrollTop = 0;
            el.scrollLeft = 0;
        });
    }

    function queueAddModalContentFocus(tabId) {
        _pendingAddModalContentFocus = tabId;
        requestAnimationFrame(() => {
            if (!_addModalUserInteracted) focusAddModalContent(tabId);
        });
        window.setTimeout(() => {
            if (!_addModalUserInteracted) focusAddModalContent(tabId, { allowFallback: true });
        }, 160);
    }

    function switchTab(tabId) {
        document.querySelectorAll('.menu-tab').forEach((btn, i) => {
            const id = Object.keys(_TAB_MAP)[i];
            btn.classList.toggle('active', id === tabId);
        });
        document.querySelectorAll('.view-section').forEach(v => {
            v.classList.remove('active');
            v.classList.add('hidden');
        });
        const view = document.getElementById(_VIEW_MAP[tabId]);
        view?.classList.remove('hidden');
        view?.classList.add('active');

        // Controle inteligente de exibição dos botões
        const modalActions = document.getElementById('modalActions');
        const mediaAppActions = document.getElementById('mediaAppActions');

        if (tabId === 'apps') {
            if (modalActions) modalActions.style.display = 'flex';
            if (mediaAppActions) mediaAppActions.style.display = 'none';
            refreshInstalledAppsView(); // Força a lista a renderizar novamente
        }
        else if (tabId === 'folders') {
            if (modalActions) modalActions.style.display = 'none';
            if (mediaAppActions) mediaAppActions.style.display = 'none';
            if (cachedFolders === null) {
                showGlobalLoading(t('foldersTitle'), t('readingApps'));
                requestFolders();
            } else {
                renderFolderList(cachedFolders);
            }
        }
        else if (tabId === 'media-apps') {
            if (modalActions) modalActions.style.display = 'none';
            if (mediaAppActions) mediaAppActions.style.display = 'flex';
            _initMediaAppsView();
        }
        else if (tabId === 'stores') {
            if (modalActions) modalActions.style.display = 'none';
            if (mediaAppActions) mediaAppActions.style.display = 'none';
            if (!supportedStores.length && Array.isArray(window._supportedStoresCatalog)) {
                supportedStores = window._supportedStoresCatalog;
            }
            renderStoreInstallList();
            postToHost({ action: 'requestStores' });
        }
        else if (tabId === 'emulators') {
            if (modalActions) modalActions.style.display = 'none';
            if (mediaAppActions) mediaAppActions.style.display = 'none';
            window.openEmulatorsView?.();
        }
        queueAddModalContentFocus(tabId);
    }
    /* Seção: Filtros e barra de filtros */
    currentSourceFilter = ['all'];
window.isBackgroundScanning = false;
window.lastScanText = t('inlineScanIdle'); // Memória para não perder o texto ao trocar de aba

window.setInlineScanStatus = function (isScanning, text) {
    window.isBackgroundScanning = isScanning;
    if (text) window.lastScanText = text; // Salva o texto!

    const statusEl = document.getElementById('inlineScanStatus');
    const textEl = document.getElementById('inlineScanText');

    if (statusEl) {
        if (isScanning) {
            statusEl.classList.add('visible');
            if (text && textEl) textEl.textContent = text;
        } else {
            statusEl.classList.remove('visible');
        }
    }
};

function buildFilterBar(apps) {
    const bar = document.getElementById('filterBar');
    if (!bar) return;

    const appPool = (Array.isArray(apps) ? apps : []).filter(a => (a.AddedTo || a.addedTo) !== 'media');
    const present = new Set(appPool.map(a => a.Source || a.source));
    const keys = ['all', ...Object.keys(FILTER_SOURCES).filter(k => k !== 'all' && FILTER_SOURCES[k].some(s => present.has(s)))];

    const sourceCount = (key) => {
        if (key === 'all') return appPool.length;
        const sources = FILTER_SOURCES[key] || [key];
        return appPool.filter(a => sources.includes(a.Source || a.source)).length;
    };

    let html = keys.map(k => {
        const isActive = currentSourceFilter.includes(k);
        const label = typeof t === 'function' ? t('filterLabels.' + k) : k;
        const count = sourceCount(k);
        return `
                <button class="filter-btn ${isActive ? 'active' : ''}" tabindex="0" data-source="${escapeHtml(k)}" aria-label="${escapeHtml(label)}: ${count}">
                    <span class="filter-label">${escapeHtml(label)}</span>
                    <span class="filter-count">${count}</span>
                </button>
            `;
    }).join('');

    // Puxa o texto salvo na memória para não sumir ao trocar de aba!
    html += `
            <div class="inline-scan-status ${window.isBackgroundScanning ? 'visible' : ''}" id="inlineScanStatus">
                <div class="inline-scan-spinner"></div>
                <span id="inlineScanText">${typeof escapeHtml === 'function' ? escapeHtml(window.lastScanText) : window.lastScanText}</span>
            </div>
        `;

    bar.innerHTML = html;

    bar.querySelectorAll('.filter-btn').forEach(btn =>
        btn.addEventListener('click', () => {
            const clicked = btn.dataset.source;

            if (clicked === 'all') {
                currentSourceFilter = ['all'];
            } else {
                currentSourceFilter = currentSourceFilter.filter(s => s !== 'all');

                if (currentSourceFilter.includes(clicked)) {
                    currentSourceFilter = currentSourceFilter.filter(s => s !== clicked);
                } else {
                    currentSourceFilter.push(clicked);
                }

                if (currentSourceFilter.length === 0) currentSourceFilter = ['all'];
            }

            applyFilterAndRender();

            setTimeout(() => {
                const alvo = document.querySelector(`.filter-bar .filter-btn[data-source="${clicked}"]`);
                if (alvo) alvo.focus();
                else document.querySelector('.filter-bar .filter-btn')?.focus();
            }, 10);
        })
    );
}

    function applyFilterAndRender() {
        let filtered;

        if (currentSourceFilter.includes('all')) {
            filtered = allInstalledApps;
        } else {
            const allowedPlatforms = currentSourceFilter.flatMap(f => FILTER_SOURCES[f]);
            filtered = allInstalledApps.filter(a => allowedPlatforms.includes(a.Source || a.source));
        }

        filtered = filtered.filter(a => (a.AddedTo || a.addedTo) !== 'media');

        populateAppModal(filtered);
    }

    function refreshInstalledAppsView() {
        const focusSnapshot = _captureInstalledAppsModalFocus();
        const activeView = document.querySelector('.view-section.active')?.id;
        const exeActive = activeView === 'view-media-apps' &&
            document.getElementById('subview-exe')?.classList.contains('active');

        if (exeActive) {
            if (document.getElementById('appListMedia')) {
                const availableApps = allInstalledApps.filter(a => (a.AddedTo || a.addedTo) !== 'game');
                _populateExeList(availableApps);
            } else {
                _renderExeAppModal();
            }
            _restoreInstalledAppsModalFocus(focusSnapshot);
            return;
        }

        applyFilterAndRender();
        _restoreInstalledAppsModalFocus(focusSnapshot);
    }

    function _filterBarSignature(apps) {
        const appPool = (Array.isArray(apps) ? apps : [])
            .filter(app => (app.AddedTo || app.addedTo) !== 'media');
        return Object.keys(FILTER_SOURCES)
            .filter(key => key === 'all' || (FILTER_SOURCES[key] || []).some(source =>
                appPool.some(app => (app.Source || app.source) === source)))
            .map(key => {
                const sources = FILTER_SOURCES[key];
                const count = key === 'all'
                    ? appPool.length
                    : appPool.filter(app => sources.includes(app.Source || app.source)).length;
                return `${key}:${count}`;
            })
            .join('|');
    }

    function _renderEmptyInstalledAppsList(appList) {
        appList.innerHTML = `
            <div class="app-scan-empty">
                <div class="app-scan-pulse"></div>
                <div>
                    <strong>Procurando jogos e aplicativos</strong>
                    <span>Os primeiros resultados aparecem aqui assim que forem encontrados.</span>
                </div>
            </div>`;
    }

    // Respostas da checagem leve não são uma troca de tela. Mantemos o DOM, o scroll
    // e o foco atuais; só os cards que realmente mudaram são atualizados.
    function _patchInstalledAppsModalInPlace() {
        const modal = document.getElementById('addGameContainer');
        const appList = document.getElementById('appList');
        if (!modal || modal.style.display === 'none' || !appList) return;

        const focusSnapshot = _captureInstalledAppsModalFocus();
        const nextFilterSignature = _filterBarSignature(allInstalledApps);
        const currentFilterSignature = Array.from(document.querySelectorAll('#filterBar .filter-btn'))
            .map(button => `${button.dataset.source}:${button.querySelector('.filter-count')?.textContent || '0'}`)
            .join('|');

        if (nextFilterSignature !== currentFilterSignature) {
            buildFilterBar(allInstalledApps);
        }

        const filtered = currentSourceFilter.includes('all')
            ? allInstalledApps
            : allInstalledApps.filter(app => currentSourceFilter
                .flatMap(filter => FILTER_SOURCES[filter] || [])
                .includes(app.Source || app.source));
        const visibleApps = filtered.filter(app => (app.AddedTo || app.addedTo) !== 'media');

        if (visibleApps.length === 0) {
            _renderEmptyInstalledAppsList(appList);
        } else {
            _syncModalAppList(appList, visibleApps, {
                counterId: 'selectionCounter',
                textId: 'selectionCounterText'
            });
        }

        document.getElementById('modalActions').style.display = 'flex';
        _modalReady = true;
        _restoreInstalledAppsModalFocus(focusSnapshot);
    }

let _modalTransitionId = 0;

function openAddModal(kind) {
    if (window.DoorpiIntro?.isRunning?.() || isSetupOpen) return;

    isModalOpen = true;
    window.updateDoorpiQuickMenuAvailability?.();
    _modalReady = false;
    _addModalUserInteracted = false;

    const modal = document.getElementById('addGameContainer');
    const modalActions = document.getElementById('modalActions');
    const mediaActions = document.getElementById('mediaAppActions');
    const title = document.getElementById('modalTitle');
    const transitionId = ++_modalTransitionId;

    modalActions.style.display = 'none';
    if (mediaActions) mediaActions.style.display = 'none';
    document.getElementById('gameGrid').style.overflowX = 'hidden';
    modal.classList.remove('is-closing');
    resetAddModalScrollPosition();
    modal.style.display = 'flex';
    if (!modal.dataset.interactionTrackerBound) {
        modal.dataset.interactionTrackerBound = 'true';
        ['pointerdown', 'keydown'].forEach(type => {
            modal.addEventListener(type, () => { _addModalUserInteracted = true; }, true);
        });
    }
    requestAnimationFrame(() => {
        if (transitionId === _modalTransitionId) modal.classList.add('is-open');
    });

    if (kind === 'stores') {
        switchTab('stores');
        return;
    }

    title.innerText = t('detectingLibrary');
    const isMedia = kind === 'media';
    window.setInlineScanStatus(true, t(isMedia ? 'inlineScanSearchingApps' : 'inlineScanSearchingGames'));
    switchTab(isMedia ? 'media-apps' : 'apps');
    postToHost({ action: 'requestInstalledApps' });
}

document.getElementById('btnAdd').addEventListener('click', () => openAddModal('games'));

document.getElementById('btnAddMedia')?.addEventListener('click', () => openAddModal('media'));

document.getElementById('btnAddStore')?.addEventListener('click', () => openAddModal('stores'));

    function closeModal() {
        window._doorpiSuppressNativeDialogPointer?.(700);
        window.quarantineDoorpiGamepadActions?.(400);
        const modal = document.getElementById('addGameContainer');
        const transitionId = ++_modalTransitionId;
        modal.classList.remove('is-open');
        modal.classList.add('is-closing');
        document.getElementById('gameGrid').style.overflowX = 'auto';
        document.getElementById('selectionCounter')?.classList.remove('visible');
        isModalOpen = false;
        window.updateDoorpiQuickMenuAvailability?.();
        hideGlobalLoading();

        postToHost({ action: 'stopAppPolling' });
        window.setTimeout(() => {
            if (transitionId !== _modalTransitionId) return;
            modal.style.display = 'none';
            modal.classList.remove('is-closing');
            window.focusFeaturedCard?.();
        }, 180);
    }

    function formatBytes(kb) {
        if (!kb) return '';
        const mb = kb / 1024;
        return mb > 1024 ? t('unitGB', (mb / 1024).toFixed(2)) : t('unitMB', mb.toFixed(0));
    }

    function _modalEscapeHtml(value) {
        const text = String(value ?? '');
        if (typeof escapeHtml === 'function') return escapeHtml(text);
        return text.replace(/[&<>"']/g, ch => ({
            '&': '&amp;',
            '<': '&lt;',
            '>': '&gt;',
            '"': '&quot;',
            "'": '&#39;'
        }[ch]));
    }

    function _modalAppKey(app) {
        const emulatorId = app?.EmulatorId || app?.emulatorId || '';
        const romPath = app?.RomPath || app?.romPath || app?.Path || app?.path || '';
        if (emulatorId && romPath) return `emulator:${emulatorId}:${romPath}`.trim().toLowerCase();
        const launch = app?.LaunchUrl || app?.launchUrl || '';
        const path = app?.Path || app?.path || '';
        const name = app?.Name || app?.name || '';
        const source = app?.Source || app?.source || '';
        return String(launch || path || `${source}:${name}`).trim().toLowerCase();
    }

    function _updateModalSelectionCounter(list, counterId, textId) {
        const count = list?.querySelectorAll('.app-item.selected')?.length || 0;
        const counter = document.getElementById(counterId);
        const text = document.getElementById(textId);
        if (text) text.innerText = count === 1 ? t('selectedOne') : t('selectedMany', count);
        counter?.classList.toggle('visible', count > 0);
    }

    function _bindModalAppSelection(item, options = {}) {
        item.onclick = function () {
            if (this.classList.contains('already-added') || this.classList.contains('admin-locked')) return;
            this.classList.toggle('selected');
            _updateModalSelectionCounter(
                this.parentElement,
                options.counterId || 'selectionCounter',
                options.textId || 'selectionCounterText'
            );
        };
    }

    function _updateModalAppItem(item, app, options = {}) {
        const isMedia = options.media === true;
        const isAdded = app.IsAdded === true || app.isAdded === true;
        const icon = app.IconBase64 || app.iconBase64 || '';
        const name = app.Name || app.name || '';
        const path = app.Path || app.path || '';
        const size = app.Size ?? app.size;
        const launch = app.LaunchUrl || app.launchUrl || '';
        const source = app.Source || app.source || '';
        const isAdminLocked = !isMedia && (app.IsAdminLocked === true || app.isAdminLocked === true);
        const addState = app.AddState || app.addState || '';
        const isPreparing = !isMedia && (addState === 'preparing' || (app.AddedTo || app.addedTo) === 'preparing-game');
        const stateLabel = isMedia ? '' : (isPreparing ? 'Preparando capa' : (isAdded ? 'Já adicionado' : ''));
        const disabled = isAdded || isAdminLocked;
        const wasSelected = item.classList.contains('selected') && !disabled;

        item.className = `app-item ${isAdded ? 'already-added' : ''} ${isAdminLocked ? 'already-added admin-locked' : ''} ${isPreparing ? 'preparing-artwork' : ''}`.trim();
        if (disabled) item.removeAttribute('tabindex');
        else item.setAttribute('tabindex', '0');

        item.dataset.appKey = _modalAppKey(app);
        item.dataset.path = path;
        item.dataset.launch = launch;
        item.dataset.name = name;
        item.dataset.source = source || '';
        item.dataset.iconBase64 = icon || '';
        item.dataset.emulatorId = app.EmulatorId || app.emulatorId || '';
        item.dataset.romPath = app.RomPath || app.romPath || '';
        item.dataset.launchCommand = app.LaunchCommand || app.launchCommand || '';
        item.dataset.emulatorDetectedName = app.EmulatorDetectedName || app.emulatorDetectedName || '';
        item.dataset.emulatorDiscPaths = JSON.stringify(app.EmulatorDiscPaths || app.emulatorDiscPaths || []);

        item.innerHTML = `
            ${icon ? `<img class="app-icon" src="data:image/png;base64,${icon}" />` : ''}
            <div class="app-item-info">
                <span class="app-name">${_modalEscapeHtml(name)}</span>
                ${!isMedia && size ? `<span class="size">${formatBytes(size)}</span>` : ''}
                ${stateLabel ? `<span class="app-state">${_modalEscapeHtml(stateLabel)}</span>` : ''}
            </div>
            ${getPlatformBadge(source)}`;

        if (wasSelected) item.classList.add('selected');
        _bindModalAppSelection(item, options);
    }

    function _dedupeModalApps(apps) {
        const uniqueApps = [];
        const seenInputKeys = new Set();
        (apps || []).forEach(app => {
            const key = _modalAppKey(app);
            if (!key || seenInputKeys.has(key)) return;
            seenInputKeys.add(key);
            uniqueApps.push(app);
        });
        return uniqueApps;
    }

    function _modalAppSignature(app) {
        return [
            _modalAppKey(app),
            app?.Name || app?.name || '',
            app?.Source || app?.source || '',
            app?.IconBase64 || app?.iconBase64 || '',
            app?.IsAdded === true || app?.isAdded === true ? '1' : '0',
            app?.AddedTo || app?.addedTo || '',
            app?.AddState || app?.addState || '',
            (app?.EmulatorDiscPaths || app?.emulatorDiscPaths || []).join('|'),
            app?.IsAdminLocked === true || app?.isAdminLocked === true ? '1' : '0',
            app?.AdminLockReason || app?.adminLockReason || ''
        ].join('\u001f');
    }

    function _modalAppListsAreEqual(current, next) {
        if (current.length !== next.length) return false;
        return current.every((app, index) => _modalAppSignature(app) === _modalAppSignature(next[index]));
    }

    function _replaceInstalledAppsIfChanged(apps) {
        const next = _dedupeModalApps(apps);
        if (_modalAppListsAreEqual(allInstalledApps, next)) return false;
        allInstalledApps = next;
        return true;
    }

    function _captureInstalledAppsModalFocus() {
        const modal = document.getElementById('addGameContainer');
        const active = document.activeElement;
        if (!modal || !active || !modal.contains(active)) return null;

        const item = active.closest?.('.app-item[data-app-key]');
        if (item) return { type: 'app', key: item.dataset.appKey || '' };

        if (active.matches?.('.filter-btn[data-source]')) {
            return { type: 'filter', source: active.dataset.source || '' };
        }

        return active.id ? { type: 'id', id: active.id } : null;
    }

    function _restoreInstalledAppsModalFocus(snapshot) {
        if (!snapshot) return;

        let target = null;
        if (snapshot.type === 'app' && snapshot.key) {
            target = document.querySelector(`.app-item[data-app-key="${CSS.escape(snapshot.key)}"]`);
        } else if (snapshot.type === 'filter' && snapshot.source) {
            target = document.querySelector(`.filter-btn[data-source="${CSS.escape(snapshot.source)}"]`);
        } else if (snapshot.type === 'id' && snapshot.id) {
            target = document.getElementById(snapshot.id);
        }

        if (target && !target.disabled && target.offsetWidth > 0 && target.offsetHeight > 0) {
            target.focus({ preventScroll: true });
        }
    }

    function _syncModalAppList(appList, apps, options = {}) {
        if (!appList) return;

        const active = document.activeElement;
        const activeKey = appList.contains(active) ? active?.dataset?.appKey || '' : '';
        const uniqueApps = _dedupeModalApps(apps);
        const selectedKeys = new Set(
            Array.from(appList.querySelectorAll('.app-item.selected[data-app-key]'))
                .map(el => el.dataset.appKey)
                .filter(Boolean)
        );
        const existing = new Map();
        Array.from(appList.querySelectorAll('.app-item[data-app-key]')).forEach(el => {
            const key = el.dataset.appKey || '';
            if (!key) return;
            if (existing.has(key)) {
                el.remove();
                return;
            }
            existing.set(key, el);
        });

        const fragment = document.createDocumentFragment();
        uniqueApps.forEach(app => {
            const key = _modalAppKey(app);
            if (!key) return;
            let item = existing.get(key);
            if (!item) {
                item = document.createElement('div');
                item.dataset.appKey = key;
            }
            _updateModalAppItem(item, app, options);
            if (selectedKeys.has(key) && !item.classList.contains('already-added') && !item.classList.contains('admin-locked')) {
                item.classList.add('selected');
            }
            fragment.appendChild(item);
            existing.delete(key);
        });

        appList.querySelectorAll('.app-scan-empty').forEach(el => el.remove());
        appList.appendChild(fragment);
        existing.forEach(el => el.remove());

        _updateModalSelectionCounter(
            appList,
            options.counterId || 'selectionCounter',
            options.textId || 'selectionCounterText'
        );

        if (activeKey) {
            const stillFocused = document.activeElement?.dataset?.appKey === activeKey;
            if (!stillFocused) {
                appList.querySelector(`.app-item[data-app-key="${CSS.escape(activeKey)}"]`)
                    ?.focus({ preventScroll: true });
            }
        }
    }

    function populateAppModal(apps) {
        const titleEl = document.getElementById('modalTitle');
        titleEl.innerText = currentSourceFilter.includes('all') ? t('selectApps') : t('showingStore', currentSourceFilter);

        const rebind = (id, fn) => {
            const btn = document.getElementById(id);
            if (!btn) return;
            const fresh = btn.cloneNode(true);
            btn.replaceWith(fresh);
            fresh.addEventListener('click', fn);
        };

        rebind('btnSearch', () => {

            if (document.getElementById('modalActions').style.display === 'none') {
                const activeView = document.querySelector('.view-section.active')?.id;

    
                if (activeView === 'view-folders') {
                    document.getElementById('btnScanFolder')?.click();
                }
             
                else if (activeView === 'view-media-apps' && document.getElementById('subview-exe')?.classList.contains('active')) {
                    document.getElementById('btnSearchMedia')?.click();
                }
                return; 
            }

           
            window.setInlineScanStatus?.(true, t('inlineScanWaitingWindows'));
            window._doorpiSuppressNativeDialogPointer?.(10 * 60 * 1000);
            postToHost({
                action: 'browseManual',
                dialogTitle: t('dlgBrowseTitle'),
                dialogFilter: t('dlgBrowseFilter'),
                loadingTitle: t('loadingAddingGame'),
                loadingSub: t('loadingFetchingCovers'),
                errorMsg: t('msgErrorOpenFile')
            });
        });

        rebind('btnScanFolder', () => {
            window.setInlineScanStatus?.(true, t('inlineScanWaitingWindows'));
            window._doorpiSuppressNativeDialogPointer?.(10 * 60 * 1000);
            postToHost({
                action: 'pickFolder',
                dialogTitle: t('dlgFolderTitle'),
                forbiddenMsg: t('msgFolderForbidden'),
                forbiddenTitle: t('msgFolderForbiddenTitle'),
                errorMsg: t('msgErrorOpenFolder')
            });
        });
        buildFilterBar(allInstalledApps);

        const appList = document.getElementById('appList');
        if (!apps || apps.length === 0) {
            appList.innerHTML = `
            <div class="app-scan-empty">
                <div class="app-scan-pulse"></div>
                <div>
                    <strong>Procurando jogos e aplicativos</strong>
                    <span>Os primeiros resultados aparecem aqui assim que forem encontrados.</span>
                </div>
            </div>`;
            document.getElementById('modalActions').style.display = 'flex';
            document.getElementById('selectionCounter')?.classList.remove('visible');
            rebindActionButtons();

      
            if (!isFolderOperationInProgress) _modalReady = true;
            return;
        }

        _syncModalAppList(appList, apps, {
            counterId: 'selectionCounter',
            textId: 'selectionCounterText'
        });
        document.getElementById('modalActions').style.display = 'flex';
        if (false) {
        appList.innerHTML = apps.map(app => {
            const isAdded = app.IsAdded === true || app.isAdded === true;
            const icon = app.IconBase64 || app.iconBase64;
            const name = app.Name || app.name;
            const path = app.Path || app.path;
            const size = app.Size ?? app.size;
            const launch = app.LaunchUrl || app.launchUrl || '';
            const source = app.Source || app.source;
            const isAdminLocked = app.IsAdminLocked === true || app.isAdminLocked === true;
            const addState = app.AddState || app.addState || '';
            const isPreparing = addState === 'preparing' || (app.AddedTo || app.addedTo) === 'preparing-game';
            const stateLabel = isPreparing ? 'Preparando capa' : (isAdded ? 'Já adicionado' : '');

            return `
            <div class="app-item ${isAdded ? 'already-added' : ''} ${isAdminLocked ? 'already-added admin-locked' : ''} ${isPreparing ? 'preparing-artwork' : ''}" ${isAdded || isAdminLocked ? '' : 'tabindex="0"'}
                 data-path="${path.replace(/\\/g, '\\\\')}" data-launch="${launch}"
                 data-name="${name.replace(/"/g, '&quot;')}" data-source="${source || ''}" data-icon-base64="${icon || ''}">
                ${icon ? `<img class="app-icon" src="data:image/png;base64,${icon}" />` : ''}
                <div class="app-item-info">
                    <span class="app-name">${name}</span>
                    ${size ? `<span class="size">${formatBytes(size)}</span>` : ''}
                    ${stateLabel ? `<span class="app-state">${stateLabel}</span>` : ''}
                </div>
                ${getPlatformBadge(source)}
            </div>`;
        }).join('');

        document.getElementById('modalActions').style.display = 'flex';
        document.getElementById('selectionCounter')?.classList.remove('visible');

        appList.querySelectorAll('.app-item:not(.already-added)').forEach(item =>
            item.addEventListener('click', function () {
                this.classList.toggle('selected');
                const count = appList.querySelectorAll('.app-item.selected').length;
                const counter = document.getElementById('selectionCounter');
                const text = document.getElementById('selectionCounterText');
                if (text) text.innerText = count === 1 ? t('selectedOne') : t('selectedMany', count);
                counter?.classList.toggle('visible', count > 0);
            })
        );
        }

        function rebindAction(id, fn) {
            const btn = document.getElementById(id);
            if (!btn) return;
            const fresh = btn.cloneNode(true);
            btn.replaceWith(fresh);
            fresh.addEventListener('click', fn);
        }

        function rebindActionButtons() {
        rebindAction('btnCancelAdd', closeModal);
        rebindAction('btnConfirmAdd', () => {
            // Verifica se a ABA PRINCIPAL DE MÍDIA é a que está visível na tela no momento
            const isMediaViewActive = document.getElementById('view-media-apps')?.classList.contains('active');

            // Se a tela de Mídia estiver aberta, repassa a ação para o controle funcionar nela
            if (isMediaViewActive) {
                if (document.getElementById('subview-web')?.classList.contains('active')) {
                    document.getElementById('btnAddWebApp')?.click();
                } else {
                    document.getElementById('btnConfirmAddMedia')?.click();
                }
                return;
            }

            // Lógica normal se estivermos na aba de JOGOS (view-apps)
            const selected = Array.from(appList.querySelectorAll('.app-item.selected')).map(el => {
                let emulatorDiscPaths = [];
                try { emulatorDiscPaths = JSON.parse(el.dataset.emulatorDiscPaths || '[]'); } catch { }
                return {
                    Name: el.dataset.name, Path: el.dataset.path, LaunchUrl: el.dataset.launch, Source: el.dataset.source || '', IconBase64: el.dataset.iconBase64 || '',
                    EmulatorId: el.dataset.emulatorId || '', RomPath: el.dataset.romPath || '', LaunchCommand: el.dataset.launchCommand || '', EmulatorDetectedName: el.dataset.emulatorDetectedName || '',
                    EmulatorDiscPaths: emulatorDiscPaths
                };
            });

            if (selected.length > 0) {
                selected.forEach(g => newGameIdsThisSession.add(g.LaunchUrl || g.Path));
                postToHost({ action: 'addSelectedGames', games: selected });
                showLoadingCards(selected.length, 'games');
                closeModal(); // Fecha instantaneamente e deixa os skeletons na UI
            } else {
                closeModal();
            }
        });
        }
        rebindActionButtons();

        // CORREÇÃO: Removemos o hideGlobalLoading() daqui também!
        if (!isFolderOperationInProgress) _modalReady = true;
    }

    /* Seção: Pastas */
    function renderStoreInstallList() {
        const list = document.getElementById('storeInstallList');
        if (!list) return;

        const stores = supportedStores || [];
        if (!stores.length) {
            list.innerHTML = `
                <div class="folder-empty">
                    <div class="folder-empty-icon">+</div>
                    <div class="folder-empty-text">${t('storesLoading')}</div>
                    <div class="folder-empty-hint">${t('storesLoadingHint')}</div>
                </div>`;
            return;
        }

        list.innerHTML = stores.map(store => {
            const id = store.Id || store.id || '';
            const name = store.Name || store.name || id;
            const installed = store.installed === true || store.Installed === true;
            const downloadUrl = store.downloadUrl || store.DownloadUrl || '';
            const logo = store.LogoStaticImage || store.logoStaticImage || store.LogoImage || store.logoImage || '';
            const grid = store.GridStaticImage || store.gridStaticImage || store.GridImage || store.gridImage || '';
            const image = logo || grid;
            const statusLabel = installed ? t('storeInstalled') : t('storeNotInstalled');
            const actionLabel = installed ? t('storeAlreadyInstalled') : t('storeOpenSite');
            const isRiot = String(id).toLowerCase() === 'riot';
            const riotInstallHint = isRiot && !installed
                ? `<small class="store-install-note">${escapeHtml(t('storeInstallRiotNote'))}</small>
                   <span class="store-install-pair" aria-hidden="true">
                       <span>Riot Client</span>
                       <span>2XKO</span>
                   </span>`
                : '';

            return `
                <button class="store-install-card ${installed ? 'installed' : ''}" type="button" tabindex="${installed || !downloadUrl ? '-1' : '0'}"
                        data-store-id="${escapeHtml(id)}" data-store-name="${escapeHtml(name)}" data-download-url="${escapeHtml(downloadUrl)}"
                        ${installed || !downloadUrl ? 'aria-disabled="true"' : ''}>
                    <span class="store-install-art">
                        ${image ? `<img src="${escapeHtml(image)}" alt="" />` : `<span>${escapeHtml((name || '?').charAt(0).toUpperCase())}</span>`}
                    </span>
                    <span class="store-install-info">
                        <strong>${escapeHtml(name)}</strong>
                        <small>${escapeHtml(statusLabel)}</small>
                        ${riotInstallHint}
                    </span>
                    <span class="store-install-action">${escapeHtml(actionLabel)}</span>
                </button>`;
        }).join('');

        list.querySelectorAll('.store-install-card').forEach(card => {
            card.addEventListener('click', () => {
                if (card.classList.contains('installed')) return;
                const url = card.dataset.downloadUrl || '';
                const storeId = card.dataset.storeId || '';
                const name = card.dataset.storeName || '';
                if (!url) return;
                if (window.hasStoreDownloadBlockingRuntime?.()) {
                    window.showStoreDownloadSessionConflict?.({ storeId, url, name });
                    return;
                }
                postToHost({ action: 'openStoreDownloadSite', storeId, url, name });
            });
        });

        requestAnimationFrame(() => {
            _modalReady = true;
            (list.querySelector('.store-install-card:not(.installed):not([aria-disabled="true"])')
                || document.querySelector('#view-stores .action-buttons button'))?.focus();
        });
    }

    window.setSupportedStoresForModal = function (stores) {
        supportedStores = Array.isArray(stores) ? stores : [];
        const activeView = document.querySelector('.view-section.active')?.id;
        if (activeView === 'view-stores') renderStoreInstallList();
    };

    function requestFolders() {
        postToHost({ action: 'requestFolders' });
    }

function renderFolderList(folders) {
    const list = document.getElementById('folderList');
    const totalBar = document.getElementById('folderTotalTime');
    if (!list) return;

    // Oculta a barra de tempo total que existia no design antigo
    if (totalBar) totalBar.style.display = 'none';

    if (!folders || folders.length === 0) {
        list.innerHTML = `
                <div class="folder-empty">
                    <div class="folder-empty-icon">◫</div>
                    <div class="folder-empty-text">${t('foldersEmpty')}</div>
                    <div class="folder-empty-hint">${t('foldersEmptyHint')}</div>
                </div>`;
        return;
    }

    list.innerHTML = folders.map(folder => {
        const isAnalyzing = folder.EstimatedMs === -1;
        const folderPath = folder.Path || folder.path || '';
        const pSafe = folderPath.replace(/\\/g, '\\\\').replace(/"/g, '&quot;');

        // Se ainda estiver na fase de engate, mostra uma opacidade leve para indicar que está sendo lido
        const analyzingClass = isAnalyzing ? 'is-analyzing' : '';

        return `
            <div class="folder-item ${analyzingClass}" data-path="${pSafe}">
                <div class="folder-item-header">
                    <div class="folder-info">
                        <span class="folder-icon">◫</span>
                        <span class="folder-path" title="${folderPath}">${folderPath}</span>
                    </div>
                    <div class="folder-actions">
                        <button class="icon-btn edit-btn" tabindex="0" data-path="${pSafe}">${t('btnEditLabel')}</button>
                        <button class="icon-btn delete-btn" tabindex="0" data-path="${pSafe}">${t('btnDeleteLabel')}</button>
                    </div>
                </div>
            </div>`;
    }).join('');

    list.querySelectorAll('.edit-btn').forEach(btn =>
        btn.addEventListener('click', e => {
            e.stopPropagation();
            window.setInlineScanStatus?.(true, t('inlineScanWaitingWindows'));
            postToHost({
                action: 'editFolder',
                path: btn.dataset.path.replace(/\\\\/g, '\\'),
                dialogTitle: t('dlgEditFolderTitle'),
                forbiddenMsg: t('msgFolderForbidden'),
                forbiddenTitle: t('msgFolderForbiddenTitle'),
                errorMsg: t('msgErrorEditFolder')
            });
        })
    );

    list.querySelectorAll('.delete-btn').forEach(btn =>
        btn.addEventListener('click', e => {
            e.stopPropagation();
            window.setInlineScanStatus?.(true, t('inlineScanUpdatingList'));
            postToHost({ action: 'deleteFolder', path: btn.dataset.path.replace(/\\\\/g, '\\') });
        })
    );
}

    // ── Utilitário compartilhado — detecta animação e salva frame estático ────────
    async function processImage(card, src, dsKey, imageType, entityId) {
        if (!src || card.dataset[dsKey]) return;
        const blob = await getAnimatedBlob(src);
        if (!blob) { card.dataset[dsKey] = src; return; }
        return new Promise(resolve => {
            const tmp = new Image(), blobUrl = URL.createObjectURL(blob);
            tmp.onload = () => {
                try {
                    const c = document.createElement('canvas');
                    c.width = tmp.naturalWidth; c.height = tmp.naturalHeight;
                    c.getContext('2d').drawImage(tmp, 0, 0);
                    postToHost({
                        action: 'saveStaticFrame',
                        gameId: entityId,
                        imageType,
                        sourceUrl: src,
                        base64: c.toDataURL('image/png')
                    });
                } catch { card.dataset[dsKey] = src; }
                finally { URL.revokeObjectURL(blobUrl); resolve(); }
            };
            tmp.onerror = () => { card.dataset[dsKey] = src; URL.revokeObjectURL(blobUrl); resolve(); };
            tmp.src = blobUrl;
        });
    }

    window.requestStaticFrameExtraction = async function ({ gameId, entityId, src, imageType }) {
        const id = entityId || gameId;
        if (!id || !src || !imageType) return false;

        const blob = await getAnimatedBlob(src);
        if (!blob) return false;

        return new Promise(resolve => {
            const tmp = new Image();
            const blobUrl = URL.createObjectURL(blob);
            let settled = false;

            const finish = (ok) => {
                if (settled) return;
                settled = true;
                URL.revokeObjectURL(blobUrl);
                resolve(!!ok);
            };

            tmp.onload = () => {
                try {
                    const c = document.createElement('canvas');
                    c.width = tmp.naturalWidth;
                    c.height = tmp.naturalHeight;
                    c.getContext('2d').drawImage(tmp, 0, 0);
                    postToHost({
                        action: 'saveStaticFrame',
                        gameId: id,
                        imageType,
                        sourceUrl: src,
                        base64: c.toDataURL('image/png')
                    });
                    finish(true);
                } catch (_) {
                    finish(false);
                }
            };
            tmp.onerror = () => finish(false);
            tmp.src = blobUrl;
        });
    };


    function moveCardToTop(card) {
        if (!card) return;
        const grid = card.closest('#gameGrid') || card.closest('#mediaGrid') || document.getElementById('gameGrid');

        grid.querySelectorAll('.card.featured').forEach(c => {
            if (c === card) return;
            c.classList.remove('featured');
            const img = c.querySelector('img');
            if (img) {
                const src = c.dataset.staticVertical || (c.dataset.isAnimated !== 'true' ? c.dataset.vertical : '');
                if (src) img.src = src;
            }
        });

        card.classList.add('featured');
        grid.prepend(card);

        const img = card.querySelector('img');
        if (img) {
            img.src = card.dataset.staticVertical || card.dataset.vertical || card.dataset.staticHorizontal || card.dataset.horizontal || '';
        }
        window.syncFeaturedCardArt?.(grid);

        grid.scrollTo({ left: 0, behavior: 'smooth' });
    }

    /* Seção: Hero background */
    let _heroTimer = null;
    let _currentBgSrc = '';
    let _heroReqId = 0;

    function cancelHeroTransition() {
        if (_heroTimer) { clearTimeout(_heroTimer); _heroTimer = null; }

        document.querySelectorAll('.crossfade-clone-heroImage, .crossfade-clone-gridBgImg').forEach(c => {
            c.style.setProperty('transition', 'opacity 0.2s ease-out', 'important');
            c.style.opacity = '0';
            setTimeout(() => { if (c.parentNode) c.remove(); }, 200);
        });
    }
    function preloadImage(src) {
        return new Promise(resolve => {
            if (!src) return resolve();
            const img = new Image();
            img.onload = resolve;
            img.onerror = resolve;
            img.src = src;
        });
    }

    async function crossfadeBanner(el, newSrc, reqId, gameBanner, igdb) {
        if (!el || !newSrc) return;
        const setFrame = image => {
            const wide = gameBanner && image.naturalHeight > 0 && Math.abs(image.naturalWidth / image.naturalHeight - 16 / 9) <= .025;
            el.toggleAttribute('data-wide-banner', !!(wide || igdb));
        };
        if (el.src === newSrc) {
            setFrame(el);
            el.style.opacity = '1';
            return;
        }

        const tempImg = new Image();
        tempImg.src = newSrc;
        try { await tempImg.decode(); } catch (e) { }

        if (reqId !== _heroReqId || !tempImg.naturalWidth) return;
        const comp = window.getComputedStyle(el);
        const cloneClass = `crossfade-clone-${el.id}`;

        document.querySelectorAll(`.${cloneClass}`).forEach(c => c.remove());

        const clone = el.cloneNode(true);
        clone.classList.add(cloneClass);
        clone.style.position = 'absolute';
        clone.style.zIndex = parseInt(comp.zIndex) + 1;
        clone.style.pointerEvents = 'none';
        clone.style.opacity = comp.opacity;
        clone.style.transition = 'opacity 0.8s cubic-bezier(0.4, 0, 0.2, 1)';

        clone.style.webkitMaskImage = comp.webkitMaskImage;
        clone.style.maskImage = comp.maskImage;
        clone.style.webkitMaskComposite = comp.webkitMaskComposite;
        clone.style.maskComposite = comp.maskComposite;

        el.parentNode.insertBefore(clone, el.nextSibling);

        el.style.transition = 'none';
        el.style.opacity = '1';
        setFrame(tempImg);
        el.src = newSrc;

        void el.offsetWidth;

        requestAnimationFrame(() => {
            clone.style.opacity = '0';
            setTimeout(() => { if (clone.parentNode) clone.remove(); }, 900);
        });
    }

    function switchHeroBackground(bgSrc, logoSrc, heroSrc, options = {}) {
        if (window._userSwitching && options.prepareSession !== true) return;


        const currentTab = (typeof window.getCurrentHomeTab === 'function') ? window.getCurrentHomeTab() : 'games';
        const gridId = currentTab === 'media' ? 'mediaGrid' : (currentTab === 'stores' ? 'storesGrid' : 'gameGrid');
        const grid = document.getElementById(gridId);

        if (grid && !grid.querySelector('.card:not(.add-card)')) {
            if (typeof clearHero === 'function') clearHero(true);
            return;
        }

        // ── CORREÇÃO: SE NÃO TEM HERO, LIMPA O FUNDO PRO BLOB ASSUMIR ──
        if (!bgSrc) {
            if (typeof clearHero === 'function') clearHero();
            return;
        }
        // ───────────────────────────────────────────────────────────────

        if (window._heroCleanupTimer) {
            clearTimeout(window._heroCleanupTimer);
            window._heroCleanupTimer = null;
        }
        const heroImg = document.getElementById('heroImage');
        const logoImg = document.getElementById('gameLogo');
        const gridBg = document.getElementById('gridBgImg');
        const bgBlur = document.getElementById('bgBlur');

        if (!bgSrc) return;

        const comparableSrc = value => {
            if (!value) return '';
            try { return new URL(value, window.location.href).href.split('?')[0]; }
            catch { return String(value).split('?')[0]; }
        };
        const requestedHeroSrc = heroSrc || bgSrc;
        const currentHeroSrc = heroImg?.getAttribute('src') || '';
        const reqId = ++_heroReqId;
        const data = options.card?.dataset;
        const gameBanner = currentTab === 'games' && (data ? !!heroSrc && [data.hero, data.staticHero].includes(heroSrc) : !!heroSrc);
        const igdb = gameBanner && data?.igdbHero === 'true';
        if (comparableSrc(_currentBgSrc) === comparableSrc(bgSrc)
            && currentHeroSrc === requestedHeroSrc && heroImg?.complete) {
            if (heroImg) crossfadeBanner(heroImg, requestedHeroSrc, reqId, gameBanner, igdb);
            if (gridBg) gridBg.style.opacity = '1';
            if (bgBlur) bgBlur.style.opacity = '1';
            if (logoImg && logoImg.src) logoImg.classList.add('visible');
            return;
        }

        _currentBgSrc = bgSrc;

        cancelHeroTransition();

        // A null logo leaves the selection's logo under the presentation owner.
        if (logoImg && logoSrc) logoImg.classList.remove('visible');

        const loadPromise = Promise.all([
            preloadImage(heroSrc || bgSrc),
            preloadImage(bgSrc),
            logoSrc ? preloadImage(logoSrc) : Promise.resolve()
        ]);
        const minTimePromise = new Promise(resolve => setTimeout(resolve, 0));

        Promise.all([loadPromise, minTimePromise]).then(() => {
            if (reqId !== _heroReqId) return;

            if (heroImg) crossfadeBanner(heroImg, requestedHeroSrc, reqId, gameBanner, igdb);

            if (gridBg) {
                gridBg.style.transition = 'none';
                gridBg.style.opacity = '1';
                gridBg.src = heroSrc || bgSrc;
            }

            if (bgBlur) {
                bgBlur.style.transition = 'none';
                bgBlur.style.opacity = '1';
                if (bgBlur.tagName === 'IMG') bgBlur.src = heroSrc || bgSrc;
            }

            if (logoImg) {
                if (logoSrc) {
                    setTimeout(() => {
                        if (reqId !== _heroReqId) return;
                        setImgSrc(logoImg, logoSrc).then(() => {
                            requestAnimationFrame(() => logoImg.classList.add('visible'));
                        });
                    }, 200);
                }
            }
        });
    }

    /* Seção: Badges e verificação de animações */
    function getPlatformBadge(source) {
        const p = PLATFORMS[source];
        if (!p) return '';
        const label = t('platformLabels.' + source);
        const inner = p.type === 'url' ? `<img src="${p.icon}" alt="${label}" />` : p.icon;
        return `<span class="platform-badge" title="${label}">${inner}</span>`;
    }

    async function getAnimatedBlob(url) {
        if (!url) return null;
        try {
            const res = await fetch(url);
            if (!res.ok) return null;
            const blob = await res.blob();
            const bytes = new Uint8Array(await blob.slice(0, 256).arrayBuffer());
            const APNG = [0x61, 0x63, 0x54, 0x4C], WEBP = [0x41, 0x4E, 0x49, 0x4D];
            let isAnim = bytes[0] === 0x47 && bytes[1] === 0x49 && bytes[2] === 0x46;
            for (let i = 0; !isAnim && i < bytes.length - 4; i++) {
                if (bytes.slice(i, i + 4).every((v, j) => v === APNG[j])) isAnim = true;
                if (bytes.slice(i, i + 4).every((v, j) => v === WEBP[j])) isAnim = true;
            }
            return isAnim ? blob : null;
        } catch { return null; }
    }

    async function setImgSrc(imgEl, src) {
        if (!imgEl) return;

        const req = Symbol();
        imgEl.__req = req;

        if (!src) {
            imgEl.removeAttribute('src');
            return;
        }

        if (imgEl.src === src || imgEl.src.endsWith(src)) {
            imgEl.style.opacity = '1';
            return;
        }

        const tmp = new Image();
        tmp.loading = "eager";
        tmp.decoding = "async";
        tmp.src = src;

        try {
            await tmp.decode();

            if (imgEl.__req === req) {
                imgEl.src = src;
                imgEl.style.transition = 'none';
                imgEl.style.opacity = '1';
            }
        } catch (e) {
            if (imgEl.__req === req) {
                imgEl.src = src;
                imgEl.style.opacity = '1';
            }
        }
    }

    function toggleNavMenu(isOpen) {
        const hint = document.getElementById('navHintDown');
        if (isOpen) {
            if (typeof _stopBlobBg === 'function') _stopBlobBg();
            document.body.classList.add('nav-menu-active');
            hint?.classList.add('visible', 'nav-open');
        } else {
            document.body.classList.remove('nav-menu-active');
            hint?.classList.remove('nav-open');
            setTimeout(() => {
                if (typeof _startBlobBg === 'function') _startBlobBg();
            }, 800);
            window.updateNavHint?.();
        }
    }


    // Para aplicar, você pode inserir dinamicamente:
    const s = document.createElement('style');

    document.head.appendChild(s);
    /* Seção: Injeção de estilos e elementos auxiliares */
    (function injectStyles() {
        const s = document.createElement('style');
        s.textContent = `
        .inline-scan-status {
        display: flex;
        align-items: center;
        gap: 8px;
        margin-left: auto; /* Empurra para o canto direito */
        font-size: 0.75rem;
        color: rgba(120, 190, 255, 0.9);
        text-transform: uppercase;
        letter-spacing: 0.05em;
        font-weight: 600;
        opacity: 0;
        pointer-events: none;
        transition: opacity 0.3s ease;
    }
    .inline-scan-status.visible {
        opacity: 1;
    }
    .inline-scan-spinner {
        width: 14px;
        height: 14px;
        border: 2px solid rgba(120, 190, 255, 0.3);
        border-top-color: rgba(120, 190, 255, 1);
        border-radius: 50%;
        animation: inlineSpin 0.8s linear infinite;
    }
    @keyframes inlineSpin { to { transform: rotate(360deg); } }
    .home-tabs-hint {
        /* margin-left: auto;  ← remover esta linha */
        display: flex;
        align-items: center;
        gap: 8px;
        font-family: 'Outfit', sans-serif;
        font-size: clamp(0.68rem, 1.05vw, 1.5rem);
        color: rgba(255, 255, 255, 1);
        letter-spacing: 0.05em;
        user-select: none;
    }
        .home-tabs-hint b {
            background: rgba(255, 255, 255, 0.08);
            border: 1px solid rgba(255, 255, 255, 0.1);
            border-radius: 4px;
            padding: 1px 5px;
            font-weight: 600;
            font-size: 0.95em;
            color: #fff;
        }
        /* ── Skeletons de Loading (Tamanho e Shimmer perfeitos) ── */
        .card.loading-card {
            pointer-events: none;
            position: relative;
            overflow: hidden;
            background: rgba(255, 255, 255, 0.02);
        }
        .card.loading-card img {
            display: none !important;
        }
        .card.loading-card::before {
            content: '';
            position: absolute;
            inset: 0;
            border-radius: inherit;
            background: linear-gradient(
                90deg,
                rgba(255,255,255,0.02) 0%,
                rgba(255,255,255,0.08) 40%,
                rgba(255,255,255,0.02) 100%
            );
            background-size: 200% 100%;
            animation: cardShimmer 1.4s ease infinite;
            z-index: 1;
        }
        @keyframes cardShimmer {
            0%   { background-position: 200% 0; }
            100% { background-position: -200% 0; }
        }
            /* Camadas de Renderização Otimizadas */
            .main-content-wrapper,
            #heroImage,
            #gridBgImg,
            #bgBlur,
            #gameLogo,
            [class*="crossfade-clone-"] {
                backface-visibility: hidden;
                transform: translateZ(0); /* Força aceleração 2D simples */
            }

            body.nav-menu-active .main-content-wrapper,
            body.nav-menu-active #heroImage,
            body.nav-menu-active #gridBgImg,
            body.nav-menu-active #bgBlur,
            body.nav-menu-active #gameLogo,
            body.nav-menu-active [class*="crossfade-clone-"],
            body.nav-menu-closing .main-content-wrapper,
            body.nav-menu-closing #heroImage,
            body.nav-menu-closing #gridBgImg,
            body.nav-menu-closing #bgBlur,
            body.nav-menu-closing #gameLogo,
            body.nav-menu-closing [class*="crossfade-clone-"] {
                will-change: transform, opacity;
            }

            /* 1. Transição com curva Sharp (Melhor para 60Hz) */
            .main-content-wrapper,
            #heroImage,
            #gridBgImg,
            #bgBlur,
            #gameLogo,[class*="crossfade-clone-"] {
                transition: transform var(--doorpi-shell-motion-panel) cubic-bezier(.22,1,.36,1),
                            opacity var(--doorpi-shell-motion-feedback) ease-out !important;
            }

            /* 2. Movimento Consistente */
            body.nav-menu-active .main-content-wrapper,
            body.nav-menu-active #heroImage,
            body.nav-menu-active #gridBgImg,
            body.nav-menu-active #bgBlur,
            body.nav-menu-active #gameLogo,
            body.nav-menu-active [class*="crossfade-clone-"] {
                transform: translateY(-100vh) !important;
                opacity: 0 !important;
            }

            /* 3. Desligar o Blur IMEDIATAMENTE (O maior peso no 60Hz) */
            body.nav-menu-active #bgBlur,
            body.nav-menu-active [class*="crossfade-clone-bgBlur"] {
                filter: none !important;
            }

            /* 4. Blob Background (Aparece sem competir com o scroll) */
            #appBlobBg {
                z-index: -1;
                pointer-events: none;
            }
        
            body.nav-menu-active #appBlobBg {
                opacity: 1 !important;
                transition: opacity 0.4s ease-in 0.2s !important; 
            }

            .nav-menu {
                transition: transform 0.5s cubic-bezier(0.2, 0.8, 0.4, 1), opacity 0.4s ease;
                transform-origin: top right;
            }
    .card.new-game {
            position: relative;
        }
        .card.new-game::before {
    content: attr(data-badge-new);
        position: absolute;
        top: clamp(8px, 0.63vw, 12px);
        left: clamp(8px, 0.63vw, 12px);
        z-index: 10;
        background: #fff;
        color: #06060e;
        font-size: clamp(0.48rem, 0.50vw, 0.60rem);
        font-weight: 800;
        letter-spacing: 0.2em;
        width: 5.4em;
        padding: 3px 7px 4px;
        border-radius: 3px;
        box-shadow: 0 2px 10px rgba(0, 0, 0, 0.6);
        animation: badge-enter 0.35s cubic-bezier(0.34, 1.56, 0.64, 1) both;
        background-image: none;
        }

    body.nav-menu-active .nav-menu {
        transform: scale(1) translateX(0) !important;
        opacity: 1;
    }
        /* ▼ Novo Indicador Sutil ▼ */
    #navHintDown {
        position: fixed;
        bottom: 0.2rem;
        left: 50%;
        transform: translateX(-50%);
        z-index: 9000;
        opacity: 0;
        pointer-events: none;
        transition: opacity 0.3s ease;
        display: flex;
        align-items: center;
        gap: clamp(12px, 1.1vw, 18px);
        color: rgba(255,255,255,.58);
        font-size: clamp(13px, .82vw, 18px);
        font-weight: 800;
        letter-spacing: .05em;
        text-transform: uppercase;
    }
    #navHintDown.visible { opacity: 1; }
    #navHintDown.nav-open { bottom: auto; top: 2rem; padding: 0; height: 24px; }
    #navHintDown.nav-open svg { transform: rotate(180deg); }
    .nav-hint-chip {
        display: inline-flex;
        align-items: center;
        gap: clamp(7px, .6vw, 10px);
        min-height: clamp(32px, 2vw, 40px);
        padding: 0 clamp(12px, .9vw, 18px);
        border-radius: 999px;
        border: 1px solid rgba(255,255,255,.12);
        background: rgba(8,9,18,.34);
        backdrop-filter: blur(10px);
        -webkit-backdrop-filter: blur(10px);
    }
    .nav-hint-chip svg {
        width: clamp(20px, 1.1vw, 28px);
        height: clamp(20px, 1.1vw, 28px);
        flex: 0 0 auto;
    }
        .context-menu {
            position: fixed;
            z-index: 26000;
            display: none;
            flex-direction: column;
            background: linear-gradient(135deg, rgba(18,21,38,.94), rgba(8,9,18,.92));
            border: 1px solid rgba(255,255,255,0.12);
            border-radius: 10px;
            padding: 7px;
            min-width: 242px;
            box-shadow: 0 22px 64px rgba(0,0,0,0.58), inset 0 1px 0 rgba(255,255,255,.06);
            backdrop-filter: blur(22px) saturate(1.12);
            opacity: 0;
            transform: scale(0.93) translateY(-5px);
            transition: opacity 0.13s ease, transform 0.13s ease;
            pointer-events: none;
        }
        .context-menu.screenshot-context { z-index: 91000; }
        .context-menu.visible {
            opacity: 1; transform: scale(1) translateY(0); pointer-events: all;
        }
        .context-menu.gpu-updater-context,
        .context-menu.bluetooth-device-context {
            min-width: 280px;
            padding: 8px;
            background: rgba(8,9,18,.98);
            border-color: rgba(255,255,255,.15);
        }
        .context-menu.gpu-updater-context .ctx-game-name,
        .context-menu.bluetooth-device-context .ctx-game-name {
            padding: 9px 12px 8px;
            max-width: 260px;
            color: rgba(255,255,255,.48);
        }
        .context-menu.gpu-updater-context .ctx-item,
        .context-menu.bluetooth-device-context .ctx-item {
            min-height: 46px;
            padding: 0 12px;
        }
        .ctx-game-name {
            padding: 10px 12px 7px;
            font-size: 10.5px;
            color: rgba(255,255,255,0.32);
            font-weight: 600;
            text-transform: uppercase;
            letter-spacing: 0.09em;
            white-space: nowrap;
            overflow: hidden;
            text-overflow: ellipsis;
            max-width: 230px;
        }
        .ctx-separator { height: 1px; background: rgba(255,255,255,0.07); margin: 6px 2px; }
        .ctx-item {
            display: flex; align-items: center; gap: 10px;
            padding: 9px 12px;
            min-height: 44px;
            border: 1px solid transparent; background: none;
            color: rgba(255,255,255,0.82);
            font-size: 13.5px; font-family: inherit; font-weight: 450;
            border-radius: 6px; cursor: pointer;
            text-align: left; width: 100%;
            transition: background 0.1s, color 0.1s, border-color 0.1s, box-shadow 0.1s;
        }
        .ctx-item:hover, .ctx-item:focus {
            background: linear-gradient(90deg, rgba(255,255,255,.14), rgba(255,255,255,.055));
            color: #fff;
            border-color: rgba(255,255,255,0.42);
            box-shadow: 0 0 0 2px rgba(255,255,255,0.10), 0 10px 20px rgba(0,0,0,.2);
            outline: none;
        }
        .ctx-item.ctx-danger:hover, .ctx-item.ctx-danger:focus { background: rgba(220,50,50,0.18); color: #ff6e6e; }
        .ctx-item .ctx-icon { width: 16px; text-align: center; opacity: 0.6; font-size: 15px; flex-shrink: 0; }
        .ctx-item.ctx-toggle-item { justify-content: space-between; gap: 16px; min-height: 50px; }
        .ctx-item.ctx-toggle-item span:not(.ctx-icon) {
            flex: 1;
            min-width: 0;
            line-height: 1.25;
        }
        .ctx-item.ctx-toggle-item .ctx-icon {
            width: 22px;
            height: 2px;
            min-width: 22px;
            display: inline-flex;
            align-items: center;
            justify-content: center;
            border-radius: 999px;
            border: 0;
            background: rgba(255,255,255,0.24);
            color: transparent;
            opacity: 1;
            font-size: 0;
            font-weight: 700;
            transition: background 0.12s ease, border-color 0.12s ease, color 0.12s ease, transform 0.12s ease;
        }
        .ctx-item.ctx-toggle-item:focus .ctx-icon,
        .ctx-item.ctx-toggle-item:hover .ctx-icon {
            background: rgba(255,255,255,0.76);
            box-shadow: 0 0 12px rgba(255,255,255,0.34);
        }
        .ctx-item.ctx-toggle-item.on {
            background: rgba(90,150,255,0.12);
            color: #fff;
        }
        .ctx-item.ctx-toggle-item.on .ctx-icon {
            background: rgba(255,255,255,0.95);
            color: transparent;
            box-shadow: 0 0 14px rgba(255,255,255,0.54);
            transform: scaleX(1.1);
        }
        .ctx-item.ctx-toggle-item:not(.on) .ctx-icon {
            color: transparent;
        }

        .edit-modal-overlay {
            position: fixed; inset: 0; z-index: 10000;
            display: flex; align-items: center; justify-content: center;
            background: radial-gradient(ellipse at 68% 15%, rgba(103,132,202,0.13), transparent 44%), rgba(3,4,10,0.58);
            backdrop-filter: blur(22px) saturate(1.12);
            animation: editOverlayIn 0.2s ease;
            transition: align-items 0.3s ease, padding-top 0.3s ease;
        }
        .media-history-confirm-overlay { position: fixed; inset: 0; z-index: 10040; display: flex; align-items: center; justify-content: center; padding: 20px; box-sizing: border-box; background: rgba(3,4,10,.68); backdrop-filter: blur(16px) saturate(1.12); animation: editOverlayIn .18s ease; }
        .media-history-confirm { width: min(520px, 94vw); box-sizing: border-box; padding: 28px; border: 1px solid rgba(255,255,255,.15); border-radius: 14px; background: linear-gradient(145deg, rgba(22,24,39,.98), rgba(9,10,18,.98)); box-shadow: 0 28px 80px rgba(0,0,0,.62), inset 0 1px 0 rgba(255,255,255,.06); color: #fff; }
        .media-history-confirm h2 { margin: 0 0 14px; font-size: clamp(1.15rem, 2vw, 1.45rem); font-weight: 620; }
        .media-history-confirm p { margin: 0; color: rgba(255,255,255,.72); font-size: 15px; line-height: 1.55; }
        .media-history-confirm-actions { display: flex; justify-content: flex-end; flex-wrap: wrap; gap: 10px; margin-top: 26px; }
        .media-history-confirm-btn { min-height: 48px; padding: 0 18px; border: 1px solid rgba(255,255,255,.17); border-radius: 8px; background: rgba(255,255,255,.07); color: #fff; font: inherit; font-weight: 600; cursor: pointer; outline: none; }
        .media-history-confirm-btn.is-danger { border-color: rgba(255,107,107,.34); background: rgba(190,45,55,.22); color: #ffdede; }
        .media-history-confirm-btn:focus, .media-history-confirm-btn:hover { border-color: rgba(255,255,255,.82); background: rgba(255,255,255,.16); box-shadow: 0 0 0 3px rgba(255,255,255,.13); }
        .media-history-confirm-btn.is-danger:focus, .media-history-confirm-btn.is-danger:hover { border-color: #ff9090; background: rgba(190,45,55,.42); }
        .edit-modal-overlay.vkb-active { align-items: center; padding-top: 0; }
        .edit-modal {
            background: linear-gradient(135deg, rgba(18,20,34,0.95), rgba(9,10,19,0.88));
            border: 1px solid rgba(255,255,255,0.12);
            border-radius: 16px;
            padding: 0;
            width: min(680px, 90vw);
            box-shadow: 0 32px 90px rgba(0,0,0,0.62), inset 0 1px 0 rgba(255,255,255,0.06);
            display: flex; flex-direction: column;
            overflow: hidden;
            animation: editModalIn 0.24s cubic-bezier(.22,1,.36,1);
        }
        .edit-modal-header {
            display: flex; align-items: center; gap: 16px;
            padding: 18px 22px;
            border-bottom: 1px solid rgba(255,255,255,0.08);
            background: linear-gradient(90deg, rgba(255,255,255,0.045), transparent);
        }
        .edit-modal-context-art { width: 58px; height: 72px; border-radius: 8px; overflow: hidden; flex: 0 0 auto; background: rgba(255,255,255,.055); border: 1px solid rgba(255,255,255,.12); box-shadow: 0 12px 26px rgba(0,0,0,.28); }
        .edit-modal-context-art img { width: 100%; height: 100%; object-fit: cover; display: block; }
        .edit-modal-title {
            font-size: clamp(1.28rem, 1.55vw, 1.75rem); font-weight: 400; color: #fff; margin: 0;
            letter-spacing: -0.02em;
        }
        .edit-modal-subtitle {
            font-size: 0.82rem; color: rgba(255,255,255,0.48);
            margin: 4px 0 0; font-weight: 400;
        }
        .edit-modal-body {
            padding: 22px;
            display: flex; flex-direction: column; gap: 20px;
            max-height: 60vh; overflow-y: auto;
        }
        .edit-artwork-actions { display: flex; flex-direction: column; gap: 10px; }
        .edit-artwork-btn {
            border: 1px solid rgba(255,255,255,0.10); background: linear-gradient(90deg, rgba(255,255,255,0.075), rgba(255,255,255,0.025));
            color: #fff; border-radius: 8px; min-height: 54px; padding: 0 16px;
            font: inherit; cursor: pointer; outline: none; text-align: left; width: 100%;
            display: flex; align-items: center; justify-content: space-between;
            transition: background .16s ease, border-color .16s ease, transform .16s ease;
        }
        .edit-artwork-btn::after { content: '›'; color: rgba(255,255,255,.58); font-size: 1.45rem; font-weight: 300; }
        .edit-artwork-btn:focus, .edit-artwork-btn:hover, .edit-artwork-btn.nav-focused-el { border-color: rgba(255,255,255,0.72); background: rgba(255,255,255,0.13); box-shadow: 0 0 0 3px rgba(255,255,255,.12), 0 12px 24px rgba(0,0,0,.22); transform: translateX(3px); }
        .edit-trailer-summary { min-height: 54px; display: grid; grid-template-columns: 42px minmax(0,1fr); align-items: center; gap: 12px; padding: 8px 12px; border: 1px solid rgba(255,255,255,.09); border-radius: 9px; background: rgba(255,255,255,.035); }
        .edit-trailer-icon { width: 38px; height: 38px; display: grid; place-items: center; border-radius: 7px; background: rgba(255,255,255,.075); color: rgba(255,255,255,.72); }
        .edit-trailer-icon svg { width: 23px; height: 23px; }
        .edit-trailer-summary > span:last-child { min-width: 0; display: flex; flex-direction: column; gap: 3px; }
        .edit-trailer-summary strong { overflow: hidden; color: rgba(255,255,255,.9); font-size: 13px; font-weight: 620; text-overflow: ellipsis; white-space: nowrap; }
        .edit-trailer-summary small { color: rgba(255,255,255,.38); font-size: 11px; }
        .edit-trailer-url-row[hidden] { display: none; }
        .edit-trailer-url-row { margin-top: 4px; }
        .edit-trailer-actions { display: grid; grid-template-columns: repeat(3, minmax(0,1fr)); gap: 8px; }
        .edit-trailer-actions .edit-artwork-btn { min-height: 46px; }
        .edit-trailer-actions .edit-artwork-btn::after { display: none; }
        .edit-trailer-actions .edit-artwork-btn.is-primary { grid-column: 1 / -1; justify-content: center; min-height: 52px; background: rgba(255,255,255,.13); border-color: rgba(255,255,255,.24); font-weight: 650; }
        .edit-trailer-actions .edit-artwork-btn.is-danger { color: rgba(255,175,175,.82); }
        .edit-trailer-actions .edit-artwork-btn:disabled { opacity: .3; pointer-events: none; }
        .artwork-wizard-overlay { position: fixed; inset: 0; z-index: 10020; display: flex; align-items: center; justify-content: center; background: rgba(0,0,0,0.62); backdrop-filter: blur(18px); }
        .artwork-wizard { width: min(1280px, 96vw); height: min(880px, 92vh); background: rgba(12,12,18,0.99); border: 1px solid rgba(255,255,255,0.11); border-radius: 22px; box-shadow: 0 30px 80px rgba(0,0,0,.82); display: flex; flex-direction: column; overflow: hidden; }
        .artwork-wizard.history-artwork-source-dialog { width: min(920px, 92vw); height: auto; border-radius: 8px; background: #10131d; }
        .history-artwork-source-subtitle { margin: 4px 0 0; color: rgba(255,255,255,.46); font-size: 13px; line-height: 1.45; }
        .history-artwork-source-grid { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 14px; }
        .history-artwork-source-card { min-height: 142px; display: flex; flex-direction: column; align-items: flex-start; justify-content: flex-end; gap: 7px; padding: 20px; border: 1px solid rgba(255,255,255,.12); border-radius: 7px; background: rgba(255,255,255,.045); color: #fff; text-align: left; font: inherit; outline: none; }
        .history-artwork-source-card strong { font-size: 16px; font-weight: 650; }
        .history-artwork-source-card span { color: rgba(255,255,255,.46); font-size: 13px; line-height: 1.4; }
        .history-artwork-source-card:focus, .history-artwork-source-card:hover { border-color: #72b8ff; background: rgba(72,145,230,.16); box-shadow: 0 0 0 3px rgba(75,155,255,.18); }
        .history-artwork-source-card:disabled { opacity: .38; cursor: not-allowed; }
        .history-artwork-source-key-hint { margin: 0; color: rgba(255,255,255,.44); font-size: 13px; }
        .history-artwork-source-actions { display: flex; justify-content: flex-end; padding-top: 4px; }
        @media (max-width: 700px) { .history-artwork-source-grid { grid-template-columns: 1fr; } }
        .artwork-wizard-head { padding: 20px 24px 14px; border-bottom: 1px solid rgba(255,255,255,.07); }
        .artwork-wizard-title { margin: 0 0 12px; font-size: 18px; color: #fff; }
        .artwork-steps { display: grid; grid-template-columns: repeat(4, 1fr); gap: 8px; }
        .artwork-step { border: 1px solid rgba(255,255,255,.08); border-radius: 999px; padding: 8px 10px; color: rgba(255,255,255,.35); text-align: center; font-size: 12px; }
        .artwork-step.active { color: #07101d; background: rgba(255,255,255,.94); border-color: #fff; }
        .artwork-step.done { color: rgba(130,210,255,.95); border-color: rgba(130,210,255,.28); }
        .artwork-wizard-body { flex: 1; min-height: 0; padding: 18px 24px; display: flex; flex-direction: column; gap: 14px; }
        .artwork-results { flex: 1; min-height: 0; overflow: auto; display: grid; gap: 18px; align-content: start; align-items: start; justify-content: stretch; justify-items: stretch; grid-auto-flow: row; grid-auto-rows: max-content; padding: 12px 16px 18px 12px; }
        .artwork-results.is-vertical { grid-template-columns: repeat(auto-fill, minmax(min(100%, 190px), 1fr)); }
        .artwork-results.is-horizontal { grid-template-columns: repeat(auto-fit, minmax(clamp(310px, 23vw, 390px), 1fr)); }
        .artwork-results.is-banner { grid-template-columns: repeat(auto-fit, minmax(320px, 1fr)); }
        .artwork-results.is-logo { grid-template-columns: repeat(auto-fit, minmax(280px, 1fr)); }
        .artwork-results.is-local { grid-template-columns: minmax(0, 1fr); }
        .artwork-choice { width: 100%; box-sizing: border-box; border: 0; border-radius: 0; background: transparent; padding: 0; overflow: visible; cursor: pointer; outline: none; display: flex; align-items: center; justify-content: center; flex: 0 0 auto; scroll-margin: 28px 18px; }
        .artwork-choice:focus, .artwork-choice:hover, .artwork-choice.nav-focused-el { transform: none; box-shadow: none; }
        .artwork-choice img, .artwork-choice video { width: 100%; height: auto; object-fit: contain; display: block; border-radius: 0; border: 2px solid transparent; box-sizing: border-box; background: rgba(255,255,255,.035); }
        .artwork-choice.vertical img, .artwork-choice.vertical video { aspect-ratio: 2 / 3; object-fit: cover; }
        .artwork-choice.horizontal img, .artwork-choice.horizontal video { aspect-ratio: 460 / 215; object-fit: cover; }
        .artwork-choice.banner img, .artwork-choice.banner video { aspect-ratio: 1920 / 620; object-fit: cover; }
         .artwork-choice.igdb.vertical img { object-fit: contain; }
        .artwork-choice.igdb.banner img, .artwork-choice.igdb.horizontal img { aspect-ratio: 16 / 9; object-fit: contain; }
        .artwork-choice.logo img, .artwork-choice.logo video { aspect-ratio: 4 / 1; object-fit: contain; min-height: 76px; }
        .artwork-choice:focus img, .artwork-choice:hover img, .artwork-choice.nav-focused-el img, .artwork-choice:focus video, .artwork-choice:hover video, .artwork-choice.nav-focused-el video { border-color: #fff; box-shadow: 0 0 0 3px #fff, 0 0 0 7px rgba(255,255,255,.20), 0 18px 42px rgba(0,0,0,.55); }
        .artwork-status { color: rgba(255,255,255,.46); font-size: 13px; }
        .artwork-search-row, .artwork-actions { display: grid; grid-template-columns: minmax(0, 1fr) auto; gap: 10px; align-items: center; }
        .artwork-actions { grid-template-columns: auto auto minmax(0, 1fr); }
        .artwork-search-box { position: relative; min-width: 0; display: flex; align-items: center; }
        .artwork-search-box .edit-modal-input { padding-left: 48px; }
        .artwork-search-badge { position: absolute; left: 12px; z-index: 1; pointer-events: none; transform: scale(.86); }
        .artwork-action-btn { display: inline-flex; align-items: center; justify-content: center; gap: 10px; }
        .artwork-local-panel { width: 100%; min-height: 360px; display: flex; flex-direction: column; align-items: center; justify-content: center; gap: 18px; border: 1px dashed rgba(255,255,255,.14); border-radius: 18px; background: rgba(255,255,255,.035); padding: 28px; box-sizing: border-box; text-align: center; }
        .artwork-local-title { color: rgba(255,255,255,.9); font-size: 16px; font-weight: 650; }
        .artwork-local-hint { color: rgba(255,255,255,.42); font-size: 13px; max-width: 460px; line-height: 1.45; }
        .artwork-local-controls { display: flex; flex-wrap: wrap; align-items: center; justify-content: center; gap: 12px; max-width: 100%; }
        .artwork-url-controls { width: min(760px, 100%); display: grid; grid-template-columns: minmax(0, 1fr) auto; gap: 12px; }
        .artwork-url-actions { grid-column: 1 / -1; display: flex; flex-wrap: wrap; justify-content: center; gap: 10px; }
        .artwork-pick-btn { max-width: min(340px, 72vw); min-height: 48px; white-space: normal; line-height: 1.25; text-align: center; }
        .artwork-local-preview { max-width: min(420px, 68vw); max-height: 250px; border-radius: 14px; object-fit: contain; background: rgba(0,0,0,.25); border: 1px solid rgba(255,255,255,.08); }
        .artwork-clear-btn { width: 46px; min-width: 46px; height: 46px; padding: 0; color: #ff7777; border-color: rgba(255,90,90,.38); font-size: 18px; font-weight: 800; }
        .artwork-results.is-progress { display: flex; align-items: stretch; justify-content: stretch; overflow: hidden; padding: 12px; }
        .artwork-progress-panel { width: 100%; min-height: 0; display: flex; flex: 1; flex-direction: column; align-items: center; justify-content: center; gap: 18px; border: 1px solid rgba(255,255,255,.10); border-radius: 18px; background: radial-gradient(circle at 50% 34%, rgba(100,157,255,.14), transparent 38%), rgba(255,255,255,.025); padding: clamp(30px, 5vw, 74px); box-sizing: border-box; text-align: center; }
        .artwork-progress-icon { width: clamp(76px, 7vw, 112px); height: clamp(76px, 7vw, 112px); display: grid; place-items: center; border-radius: 50%; border: 1px solid rgba(255,255,255,.16); background: rgba(255,255,255,.075); color: rgba(255,255,255,.94); box-shadow: 0 18px 54px rgba(0,0,0,.28); }
        .artwork-progress-icon svg { width: 48%; height: 48%; fill: none; stroke: currentColor; stroke-width: 1.7; stroke-linecap: round; stroke-linejoin: round; }
        .artwork-progress-icon.is-processing svg { animation: artwork-progress-pulse 1.45s ease-in-out infinite; }
        .artwork-progress-icon.is-complete { color: #a9e6bf; border-color: rgba(115,220,154,.34); background: rgba(87,183,123,.12); }
        .artwork-progress-title { color: #fff; font-size: clamp(22px, 2vw, 32px); font-weight: 620; letter-spacing: -.02em; }
        .artwork-progress-category { min-height: 20px; color: rgba(255,255,255,.54); font-size: clamp(13px, 1vw, 16px); }
        .artwork-progress-track { width: min(620px, 76vw); height: 7px; overflow: hidden; border-radius: 999px; background: rgba(255,255,255,.10); box-shadow: inset 0 1px 2px rgba(0,0,0,.32); }
        .artwork-progress-fill { width: 0%; height: 100%; border-radius: inherit; background: linear-gradient(90deg, #76aaff, #b3d5ff); box-shadow: 0 0 18px rgba(103,166,255,.42); transition: width .16s linear; }
        .artwork-progress-track.is-indeterminate .artwork-progress-fill { width: 34%; animation: artwork-progress-slide 1.2s ease-in-out infinite; }
        .artwork-progress-detail { min-height: 20px; color: rgba(255,255,255,.38); font-size: 12px; font-variant-numeric: tabular-nums; }
        @keyframes artwork-progress-slide { 0% { transform: translateX(-110%); } 100% { transform: translateX(310%); } }
        @keyframes artwork-progress-pulse { 0%, 100% { opacity: .52; transform: scale(.92); } 50% { opacity: 1; transform: scale(1.04); } }
        .edit-modal-field { display: flex; flex-direction: column; gap: 6px; }
        .edit-modal-label {
            font-size: 10px; text-transform: uppercase; letter-spacing: 0.10em;
            color: rgba(255,255,255,0.32); font-weight: 600;
        }
        .edit-modal-input {
            background: rgba(255,255,255,0.06);
            border: 1px solid rgba(255,255,255,0.10);
            border-radius: 9px; padding: 11px 14px;
            color: #fff; font-size: 15px; font-family: inherit;
            outline: none; width: 100%; box-sizing: border-box;
            transition: border-color 0.15s, box-shadow 0.15s, background 0.15s;
            cursor: pointer;
            caret-color: rgba(100,160,255,0.9);
        }
        .edit-modal-input:hover {
            background: rgba(255,255,255,0.08);
            border-color: rgba(255,255,255,0.18);
        }
        .edit-modal-input:focus {
            background: rgba(255,255,255,0.07);
            border-color: rgba(100,160,255,0.5);
            box-shadow: 0 0 0 3px rgba(100,160,255,0.09);
        }
        .edit-modal-input.vkb-active {
            border-color: rgba(100,160,255,0.6);
            box-shadow: 0 0 0 3px rgba(100,160,255,0.12);
        }
        .edit-command-row { display: grid; grid-template-columns: minmax(0, 1fr) auto; gap: 10px; align-items: stretch; }
        .edit-command-row .edit-modal-input { min-width: 0; font-family: 'Cascadia Mono', 'Consolas', monospace; font-size: 13px; }
        .edit-command-browse { min-width: 104px; padding-inline: 16px; }
        .edit-modal-input-hint {
            font-size: 10px; color: rgba(255,255,255,0.22);
            display: flex; align-items: center; gap: 4px;
        }
        .edit-modal-actions {
            display: flex; gap: 8px; justify-content: flex-end;
            padding: 12px 18px 16px;
            border-top: 1px solid rgba(255,255,255,0.08);
            background: rgba(255,255,255,0.025);
        }

        .edit-modal-actions [hidden] { display:none !important; }

        .vkb-overlay {
            position: fixed;
            bottom: 0; left: 0; right: 0;
            z-index: 30000;
            padding: 0 clamp(24px, 4vw, 80px) clamp(24px, 3vh, 48px);
            background: linear-gradient(to top, rgba(18,22,38,0.94) 62%, rgba(18,22,38,0.76) 86%, transparent 100%);
            transform: translateY(100%);
            transition: transform 0.32s cubic-bezier(0.25,0.46,0.45,0.94);
            user-select: none;
        }
        .vkb-overlay.visible { transform: translateY(0); }

        .vkb-preview-wrap {
            display: flex; align-items: center; gap: 12px;
            margin-bottom: clamp(12px, 2vh, 22px);
            padding: 0 2px;
        }
        .vkb-preview-label {
            font-size: clamp(10px, 1.1vw, 14px);
            font-weight: 600; text-transform: uppercase;
            letter-spacing: 0.09em; color: rgba(255,255,255,0.3);
            white-space: nowrap; flex-shrink: 0;
        }
        .vkb-preview-text {
            flex: 1;
            font-size: clamp(16px, 1.8vw, 26px);
            font-weight: 500; color: #fff;
            padding: clamp(7px, 1vh, 12px) clamp(12px, 1.4vw, 18px);
            background: rgba(255,255,255,0.06);
            border: 1px solid rgba(255,255,255,0.12);
            border-radius: 10px;
            min-height: clamp(38px, 5vh, 56px);
            display: flex; align-items: center;
            white-space: nowrap; overflow: hidden;
        }
        .vkb-cursor {
            display: inline-block; width: 2px;
            height: 1.1em; background: rgba(255,255,255,0.9);
            margin-left: 2px; vertical-align: middle;
            animation: vkbBlink 1s step-end infinite;
        }
        @keyframes vkbBlink { 0%,100%{opacity:1} 50%{opacity:0} }

        .vkb-grid {
            display: grid;
            grid-template-columns: repeat(10, clamp(42px, 3.8vw, 95px));
            gap: clamp(4px, 0.5vh, 7px) clamp(4px, 0.38vw, 6px);
            width: fit-content;
            margin: 0 auto;
        }
        .vkb-overlay.numeric .vkb-grid {
            grid-template-columns: repeat(3, clamp(64px, 5.6vw, 120px));
        }
        .vkb-overlay.numeric .vkb-key {
            width: clamp(64px, 5.6vw, 120px);
            height: clamp(54px, 5.2vw, 86px);
            font-size: clamp(18px, 1.8vw, 28px);
            font-weight: 650;
        }
        .vkb-overlay.numeric .vkb-key[data-key="cancel"],
        .vkb-overlay.numeric .vkb-key[data-key="ok"] {
            grid-column: span 1;
            width: clamp(64px, 5.6vw, 120px);
            height: clamp(54px, 5.2vw, 86px);
            font-size: clamp(12px, 1.1vw, 16px);
        }

        .vkb-key {
            width: clamp(42px, 3.8vw, 90px);
            height: clamp(42px, 3.8vw, 75px);
            padding: 0;
            background: rgba(255,255,255,0.08);
            border: 1px solid rgba(255,255,255,0.11);
            border-bottom: 0;
            border-radius: clamp(7px, 0.6vw, 10px);
            color: rgba(255,255,255,0.88);
            font-size: clamp(13px, 1.2vw, 18px);
            font-weight: 500; font-family: inherit;
            display: flex; align-items: center; justify-content: center;
            cursor: pointer;
            contain: layout paint style;
            transition: background-color 0.05s, border-color 0.05s, color 0.05s;
            outline: none;
            min-width: 0;
            box-sizing: border-box;
        }
        .vkb-key:hover { background: rgba(255,255,255,0.13); color: #fff; }
        .vkb-key:focus {
            background: rgba(255,255,255,0.97);
            color: #080810;
            border-color: transparent;
            border-bottom-color: rgba(0,0,0,0.25);
            outline: 2px solid rgba(255,255,255,0.72);
            outline-offset: 1px;
            z-index: 1;
            position: relative;
        }
        .vkb-key:active { background: rgba(255,255,255,0.82); }

        .vkb-key[data-key="space"] {
            grid-column: span 5;
            height: clamp(52px, 4.8vw, 70px);
            font-size: clamp(12px, 1.2vw, 16px);
            letter-spacing: 0.08em;
            color: rgba(255,255,255,0.45);
            width: 100%;
        }
        .vkb-key[data-key="space"]:focus { color: rgba(0,0,0,0.65); }
        .vkb-key[data-key="cancel"] {
            grid-column: span 2;
            height: clamp(52px, 4.8vw, 70px);
            color: rgba(255,255,255,0.6);
            font-size: clamp(12px, 1.2vw, 16px);
            font-weight: 500;
            width: 100%;
        }
        .vkb-key[data-key="ok"] {
            grid-column: span 2;
            height: clamp(52px, 4.8vw, 70px);
            background: rgba(50,110,255,0.32);
            border-color: rgba(50,110,255,0.55);
            color: rgba(170,205,255,0.95);
            font-weight: 650;
            font-size: clamp(12px, 1.2vw, 16px);
            width: 100%;
        }
        .vkb-key[data-key="ok"]:focus {
            background: rgb(50,110,255); color: #fff;
            border-color: transparent;
            outline-color: rgba(115,165,255,0.9);
        }
        .vkb-overlay.numeric .vkb-key[data-key="cancel"],
        .vkb-overlay.numeric .vkb-key[data-key="ok"] {
            grid-column: span 1 !important;
            width: clamp(64px, 5.6vw, 120px) !important;
            height: clamp(54px, 5.2vw, 86px) !important;
        }
        .vkb-key[data-key="⌫"]     { color: rgba(255,110,110,0.85); font-size: clamp(16px,1.7vw,23px); }
        .vkb-key[data-key="⌫"]:focus { color: #b00; }
        .vkb-key[data-key="shift"]  { font-size: clamp(15px,1.6vw,22px); }
        .vkb-key[data-key="shift"].shifted {
            background: rgba(255,255,255,0.2);
            border-color: rgba(255,255,255,0.3);
            color: #fff;
        }
        .vkb-key[data-key="shift"].shifted:focus { background: rgba(255,255,255,0.97); color: #080810; }

        .vkb-overlay {
            top: 50%; left: 50%; right: auto; bottom: auto;
            z-index: 30000;
            display: none;
            padding: clamp(10px, 1.2vh, 16px);
            background:
                radial-gradient(ellipse at 78% 0%, rgba(112,146,235,0.10), transparent 42%),
                linear-gradient(135deg, rgba(36,40,60,0.96), rgba(17,20,34,0.94));
            border: 1px solid rgba(255,255,255,0.17);
            border-radius: clamp(14px, 1.1vw, 20px);
            box-shadow: 0 18px 42px rgba(0,0,0,0.42), inset 0 1px 0 rgba(255,255,255,0.10);
            contain: layout paint style;
            isolation: isolate;
            opacity: 0;
            transform: translate(-50%, 10px) scale(0.985);
            transition: opacity 0.16s ease, transform 0.16s ease;
        }
        .vkb-overlay.visible { opacity: 1; transform: translate(-50%, 0) scale(1); }
        .vkb-preview-wrap { gap: clamp(8px, 0.8vw, 14px); margin-bottom: clamp(8px, 1vh, 14px); }
        .vkb-preview-label { font-size: clamp(9px, 0.72vw, 12px); }
        .vkb-preview-text {
            font-size: clamp(14px, 1.05vw, 20px);
            padding: clamp(7px, 0.8vh, 10px) clamp(10px, 1vw, 16px);
            min-height: clamp(34px, 4vh, 48px);
        }
        .vkb-pending-accent { margin-left: 8px; color: rgba(255,185,90,0.96); font-weight: 800; }
        .vkb-grid { display: flex; flex-direction: column; gap: clamp(5px, 0.55vh, 8px); width: auto; margin: 0; }
        .vkb-row { display: flex; justify-content: center; gap: clamp(5px, 0.45vw, 8px); }
        .vkb-key {
            position: relative;
            width: auto;
            flex: var(--vkb-unit, 1) 1 0;
            min-width: clamp(34px, 2.4vw, 58px);
            height: clamp(36px, 3.2vw, 58px);
            border-bottom-width: 0;
            font-size: clamp(12px, 0.95vw, 17px);
        }
        .vkb-key:focus { transform: none; }
        .vkb-key-label { pointer-events: none; white-space: nowrap; }
        .vkb-pad-icon {
            position: absolute; top: 4px; right: 5px;
            min-width: 16px; height: 16px; padding: 0 4px;
            border-radius: 8px; background: rgba(255,255,255,0.12);
            color: rgba(255,255,255,0.75);
            display: flex; align-items: center; justify-content: center;
            font-size: 8px; line-height: 1; font-weight: 850; letter-spacing: 0;
        }
        .vkb-pad-icon.start { min-width: 20px; border-radius: 5px; }
        .vkb-key.space-key {
            height: clamp(42px, 3.6vw, 62px);
            font-size: clamp(11px, 0.82vw, 14px);
            letter-spacing: 0.08em;
            color: rgba(255,255,255,0.45);
        }
        .vkb-key.space-key:focus { color: rgba(0,0,0,0.65); }
        .vkb-key[data-key="CANCEL"] { color: rgba(255,255,255,0.6); font-size: clamp(11px, 0.85vw, 15px); font-weight: 500; }
        .vkb-key[data-key="ENTER"] {
            background: rgba(50,110,255,0.32);
            border-color: rgba(50,110,255,0.55);
            color: rgba(170,205,255,0.95);
            font-weight: 650;
            font-size: clamp(11px, 0.85vw, 15px);
        }
        .vkb-key[data-key="ENTER"]:focus {
            background: rgb(50,110,255); color: #fff; border-color: transparent;
            box-shadow: none;
            outline-color: rgba(115,165,255,0.9);
        }
        .vkb-key[data-key="BKSP"] { color: rgba(255,110,110,0.85); font-size: clamp(11px, 0.85vw, 15px); }
        .vkb-key[data-key="BKSP"]:focus { color: #b00; }
        .vkb-key[data-key="SHIFT"] { font-size: clamp(11px, 0.85vw, 15px); }
        .vkb-key[data-key="SHIFT"].shifted {
            background: rgba(255,255,255,0.2);
            border-color: rgba(255,255,255,0.3);
            color: #fff;
        }
        .vkb-key[data-key="SHIFT"].shifted:focus { background: rgba(255,255,255,0.97); color: #080810; }
        .vkb-key.accent-pending {
            background: rgba(255,145,45,0.34);
            border-color: rgba(255,180,90,0.78);
            color: #fff;
        }
        .vkb-overlay.numeric { width: min(360px, calc(100vw - 32px)) !important; }
        .vkb-overlay.numeric .vkb-row { gap: 7px; }
        .vkb-overlay.numeric .vkb-key {
            min-width: 0;
            height: clamp(44px, 4.2vw, 68px);
            font-size: clamp(16px, 1.3vw, 24px);
            font-weight: 650;
        }

        @keyframes editOverlayIn { from{opacity:0} to{opacity:1} }
        @keyframes editModalIn   { from{opacity:0;transform:scale(0.93) translateY(10px)} to{opacity:1;transform:scale(1) translateY(0)} }
    
    /* ── Novo Indicador de Menu (Seta) Robustez Total ── */

            @media (min-height: 1080px) {
            #navHintDown { bottom: 3px; padding:6px 90px; }
            #navHintDown svg { width: clamp(28px, 1.5vw, 34px); height: clamp(28px, 1.5vw, 34px); }
        }

    /* Texto opcional abaixo da seta se quiser (ou deixe vazio) */
    .nav-hint-text {
        font-size: clamp(11px, 1.3vmin, 16px);
        color: rgba(255, 255, 255, 0.5);
        text-transform: uppercase;
        letter-spacing: 0.1em;
        font-weight: 600;
    }

    @keyframes navHintBounce {
        0%, 100% { transform: translate(-50%, 0); }
        50% { transform: translate(-50%, 8px); }
    }
    .nav-hint-icon {
        background: rgba(255,255,255,0.08);
        border: 1px solid rgba(255,255,255,0.15);
        border-radius: clamp(4px, 0.8vw, 8px);
        padding: clamp(3px, 0.5vw, 6px) clamp(6px, 1vw, 12px);
        font-size: clamp(12px, 1.25vw, 16px);
        color: #fff;
        display: flex;
        align-items: center;
        justify-content: center;
    }
    .edit-toggle-row {
        display: flex;
        align-items: center;
        gap: 14px;
        cursor: pointer;
        padding: 11px 14px;
        background: rgba(255,255,255,0.04);
        border: 1px solid rgba(255,255,255,0.08);
        border-radius: 9px;
        transition: background 0.15s;
        user-select: none;
    }
    .edit-toggle-row:hover {
        background: rgba(255,255,255,0.07);
        border-color: rgba(255,255,255,0.14);
    }
    .edit-toggle-switch {
        position: relative;
        width: 36px;
        height: 20px;
        flex-shrink: 0;
    }
    .edit-toggle-switch input {
        position: absolute;
        opacity: 0;
        width: 100%;
        height: 100%;
        margin: 0;
        cursor: pointer;
    }
    .edit-toggle-slider {
        position: absolute;
        inset: 0;
        background: rgba(255,255,255,0.15);
        border-radius: 20px;
        transition: background 0.2s;
        pointer-events: none;
    }
    .edit-toggle-slider::before {
        content: '';
        position: absolute;
        width: 14px;
        height: 14px;
        left: 3px;
        top: 3px;
        background: #fff;
        border-radius: 50%;
        transition: transform 0.2s;
        box-shadow: 0 1px 4px rgba(0,0,0,0.4);
    }
    .edit-toggle-switch input:checked ~ .edit-toggle-slider {
        background: rgba(80,140,255,0.65);
    }
    .edit-toggle-switch input:checked ~ .edit-toggle-slider::before {
        transform: translateX(16px);
    }
    .edit-toggle-label {
        font-size: 14px;
        color: rgba(255,255,255,0.8);
        flex: 1;
        line-height: 1.4;
    }
    .edit-toggle-row:focus {
        outline: none;
        border-color: rgba(255,255,255,0.3);
        background: rgba(255,255,255,0.09);
        box-shadow: 0 0 0 2px rgba(255,255,255,0.15);
    }
    .edit-category-options {
        display: grid;
        grid-template-columns: repeat(2, minmax(0, 1fr));
        gap: 9px;
    }
    .edit-category-option {
        min-height: 68px;
        padding: 11px 13px;
        display: flex;
        flex-direction: column;
        justify-content: center;
        align-items: flex-start;
        gap: 4px;
        border: 1px solid rgba(255,255,255,.10);
        border-radius: 9px;
        background: rgba(255,255,255,.035);
        color: #fff;
        font: inherit;
        text-align: left;
        outline: none;
        cursor: pointer;
        transition: background .14s ease, border-color .14s ease, box-shadow .14s ease;
    }
    .edit-category-option strong { font-size: 13px; font-weight: 650; }
    .edit-category-option small { color: rgba(255,255,255,.43); font-size: 11px; line-height: 1.3; }
    .edit-category-option[data-media-history-category="disabled"] { grid-column: 1 / -1; }
    .edit-category-option.active {
        border-color: rgba(115,174,255,.62);
        background: rgba(78,132,218,.15);
    }
    .edit-category-option:focus,
    .edit-category-option:hover {
        border-color: rgba(255,255,255,.78);
        background: rgba(255,255,255,.12);
        box-shadow: 0 0 0 3px rgba(255,255,255,.11), 0 10px 22px rgba(0,0,0,.22);
    }

        .context-menu.ctx-condensed [data-ctx-secondary] { display:none !important; }
        .context-menu[role="menu"] { padding:10px; border-radius:6px; max-height:calc(100vh - 20px); overflow-y:auto; }
        .context-menu[role="menu"] .ctx-game-name { padding:10px 14px 14px; font-weight:600; }
        .context-menu[role="menu"] .ctx-item { border-radius:3px; min-height:2.8em; padding-inline:14px; }
        .context-menu .ctx-item:not(.ctx-toggle-item) .ctx-icon { display:none; }
        .context-menu #ctxMoreActions::after { content:'›'; margin-inline-start:auto; }

.artwork-format-heading { grid-column: 1 / -1; margin: .4em 0 0; }
.artwork-choice { flex-direction: column; }
.artwork-dimensions { color: #fff; font-size: .85em; margin-top: .25em; }

.artwork-format-shortcuts { display:flex; flex-wrap:wrap; gap:10px; }
.artwork-format-shortcuts:empty { display:none; }
.artwork-provider-note { margin: 8px 0 0; color: #c3c8d4; font-size: .875em; }
`;
        document.head.appendChild(s);
    })();

    /* ── Menu de Contexto & Outros ── */
    // ══════════════════════════════════════════════════════════════════════════
    // Context Menu
    // ══════════════════════════════════════════════════════════════════════════

    const _ctxMenu = (() => {
        const el = document.createElement('div');
        el.className = 'context-menu';
        el.setAttribute('role', 'menu');
        el.innerHTML = `
            <div class="ctx-game-name" id="ctxGameName"></div>
            <button class="ctx-item ctx-primary-action" id="ctxRuntimeAction" role="menuitem">
                <span class="ctx-icon">▶</span> <span id="ctxRuntimeActionText">${t('ctxStart')}</span>
            </button>
            <button class="ctx-item" id="ctxMoreActions" role="menuitem" aria-expanded="false" data-i18n="ctxMoreActions">${t('ctxMoreActions')}</button>
            <button class="ctx-item ctx-toggle-item" id="ctxStoreGamepadControl" role="menuitem">
                <span id="ctxStoreGamepadControlText">${t('storeDisableGamepadControl')}</span> <span class="ctx-icon"></span>
            </button>
            <button class="ctx-item ctx-toggle-item" id="ctxStoreAutoAdd" role="menuitem">
                <span id="ctxStoreAutoAddText">${t('storeAutoAddQuickToggle')}</span> <span class="ctx-icon"></span>
            </button>
            <div class="ctx-separator"></div>
            <button class="ctx-item" id="ctxExtensions" role="menuitem">
                <span class="ctx-icon">+</span> <span data-i18n="manageExtensions">${t('manageExtensions')}</span>
            </button>
            <button class="ctx-item" id="ctxSharing" role="menuitem">
                <span class="ctx-icon">=</span> <span data-i18n="accountSharingLabel">${t('accountSharingLabel')}</span>
            </button>
            <div class="ctx-separator"></div>
            <button class="ctx-item" id="ctxProfileSaves" role="menuitem">${t('profileSavesTitle')}</button>
            <button class="ctx-item" id="ctxEdit" role="menuitem">
                <span class="ctx-icon">✎</span> <span data-i18n="ctxEditName">${t('ctxEditName')}</span>
            </button>
            <div class="ctx-separator"></div>
            <button class="ctx-item ctx-danger" id="ctxDelete" role="menuitem">
                <span class="ctx-icon">✕</span> <span data-i18n="ctxRemoveGame">${t('ctxRemoveGame')}</span>
            </button>
            <button class="ctx-item ctx-danger" id="ctxDeleteMediaPermanent" role="menuitem">
                <span class="ctx-icon">⊘</span> <span>${t('mediaHistoryDeletePermanent')}</span>
            </button>
            <div class="ctx-separator" id="ctxScreenshotSeparator"></div>
            <button class="ctx-item" id="ctxScreenshotShareX" role="menuitem" style="display:none">
                <span class="ctx-icon">𝕏</span> <span>${t('screenshotShareToX')}</span>
            </button>
            <button class="ctx-item" id="ctxScreenshotMove" role="menuitem" style="display:none">
                <span class="ctx-icon">↗</span> <span>${t('screenshotMoveToFolder')}</span>
            </button>
            <button class="ctx-item ctx-danger" id="ctxScreenshotDelete" role="menuitem" style="display:none">
                <span class="ctx-icon">✕</span> <span>${t('screenshotDelete')}</span>
            </button>
        `;
        document.body.appendChild(el);
        return el;
    })();

    let _ctxCard = null;
    let _ctxReturnKey = null;
    let _mediaPermanentDialog = null;
    let _doorpiGameCloseReturnTarget = null;

    function _closeMediaPermanentDialog(options = {}) {
        if (!_mediaPermanentDialog) return false;
        _mediaPermanentDialog.remove();
        _mediaPermanentDialog = null;
        if (options.restoreFocus !== false) {
            requestAnimationFrame(() => _ctxMenu.querySelector('#ctxDeleteMediaPermanent')?.focus());
        }
        return true;
    }

    function _openMediaPermanentDialog(message, onConfirm) {
        _closeMediaPermanentDialog();
        const overlay = document.createElement('div');
        overlay.className = 'media-history-confirm-overlay';
        overlay.innerHTML = `
            <section class="media-history-confirm" role="dialog" aria-modal="true" aria-labelledby="mediaHistoryConfirmTitle" aria-describedby="mediaHistoryConfirmMessage">
                <h2 id="mediaHistoryConfirmTitle">${t('mediaHistoryDeletePermanent')}</h2>
                <p id="mediaHistoryConfirmMessage"></p>
                <div class="media-history-confirm-actions">
                    <button type="button" class="media-history-confirm-btn" data-confirm-cancel>${t('btnCancel')}</button>
                    <button type="button" class="media-history-confirm-btn is-danger" data-confirm-delete>${t('mediaHistoryDeletePermanent')}</button>
                </div>
            </section>`;
        overlay.querySelector('#mediaHistoryConfirmMessage').textContent = message;
        const cancel = overlay.querySelector('[data-confirm-cancel]');
        const confirm = overlay.querySelector('[data-confirm-delete]');
        cancel.addEventListener('click', () => _closeMediaPermanentDialog());
        confirm.addEventListener('click', () => {
            _closeMediaPermanentDialog({ restoreFocus: false });
            onConfirm();
        });
        overlay.addEventListener('mousedown', event => {
            if (event.target === overlay) _closeMediaPermanentDialog();
        });
        document.body.appendChild(overlay);
        _mediaPermanentDialog = overlay;
        requestAnimationFrame(() => cancel.focus());
    }

    window._doorpiMediaPermanentDialogIsOpen = () => !!_mediaPermanentDialog;
    window._doorpiMediaPermanentDialogBack = _closeMediaPermanentDialog;

    document.addEventListener('keydown', event => {
        if (!_mediaPermanentDialog) return;
        if (event.key === 'ArrowLeft' || event.key === 'ArrowRight' || event.key === 'ArrowUp' || event.key === 'ArrowDown') {
            event.preventDefault();
            event.stopImmediatePropagation();
            const buttons = Array.from(_mediaPermanentDialog.querySelectorAll('button'));
            const current = buttons.indexOf(document.activeElement);
            buttons[(current + 1 + buttons.length) % buttons.length]?.focus();
        } else if (event.key === 'Tab') {
            event.preventDefault();
            event.stopImmediatePropagation();
            const buttons = Array.from(_mediaPermanentDialog.querySelectorAll('button'));
            const current = Math.max(0, buttons.indexOf(document.activeElement));
            buttons[(current + (event.shiftKey ? buttons.length - 1 : 1)) % buttons.length]?.focus();
        } else if (event.key === 'Escape' || event.key === 'Backspace') {
            event.preventDefault();
            event.stopImmediatePropagation();
            _closeMediaPermanentDialog();
        }
    }, true);

    function _getCtxReturnKey(card) {
        if (!card) return null;
        return {
            gridId: card.closest?.('#gameGrid, #mediaGrid, #storesGrid')?.id || '',
            gameId: card.dataset.gameId || '',
            appId: card.dataset.appId || '',
            appUrl: card.dataset.appUrl || '',
            id: card.dataset.id || '',
            channel: card.dataset.channel || '',
            updaterId: card.dataset.updaterId || '',
            deviceId: card.dataset.deviceId || '',
            historyGameName: card.dataset.historyGameName || '',
            historyGameId: card.dataset.historyGameId || ''
        };
    }

    function _findCtxReturnCard(key) {
        if (!key) return null;
        const root = key.gridId ? document.getElementById(key.gridId) : document;
        const cards = Array.from((root || document).querySelectorAll('.card, [data-gpu-updater-card="true"], [data-bluetooth-device-card="true"], [data-history-game-name]'));
        return cards.find(card => {
            if (key.gameId && card.dataset.gameId === key.gameId) return true;
            if (key.appId && card.dataset.appId === key.appId) return true;
            if (key.appUrl && card.dataset.appUrl === key.appUrl) return true;
            if (key.id && card.dataset.id === key.id) return true;
            if (key.updaterId && card.dataset.updaterId === key.updaterId) return true;
            if (key.deviceId && card.dataset.deviceId === key.deviceId) return true;
            if (key.historyGameId && card.dataset.historyGameId === key.historyGameId) return true;
            if (key.historyGameName && card.dataset.historyGameName === key.historyGameName) return true;
            return false;
        }) || null;
    }

    function _restoreCtxReturnFocus(card, key) {
        const target = (card && card.isConnected) ? card : _findCtxReturnCard(key);
        if (!target) return false;
        target.focus({ preventScroll: true });
        target.scrollIntoView?.({ behavior: 'smooth', block: 'nearest', inline: 'nearest' });
        target._startInteraction?.();
        return document.activeElement === target;
    }

    window._doorpiRestoreGameCloseReturnFocus = () => {
        const target = _doorpiGameCloseReturnTarget;
        _doorpiGameCloseReturnTarget = null;
        return target ? _restoreCtxReturnFocus(target.card, target.key) : false;
    };

    window._doorpiGetGameCloseVisualContext = () => {
        const card = _doorpiGameCloseReturnTarget?.card;
        if (!card) return {};
        return {
            gridImage: card.dataset.staticVertical || card.dataset.vertical ||
                card.dataset.staticHorizontal || card.dataset.horizontal || '',
            heroImage: card.dataset.staticHero || card.dataset.hero || ''
        };
    };

    function _isCtxItemVisible(el) {
        return !!el && el.style.display !== 'none' && getComputedStyle(el).display !== 'none';
    }

    function _syncCtxMenuSeparators() {
        const children = Array.from(_ctxMenu.children);
        const separators = children.filter(child => child.classList?.contains('ctx-separator'));
        separators.forEach(separator => { separator.style.display = 'none'; });

        const visibleItems = children.filter(child =>
            child.classList?.contains('ctx-item') && _isCtxItemVisible(child));
        for (let i = 1; i < visibleItems.length; i++) {
            const previousIndex = children.indexOf(visibleItems[i - 1]);
            const currentIndex = children.indexOf(visibleItems[i]);
            const separator = children
                .slice(previousIndex + 1, currentIndex)
                .filter(child => child.classList?.contains('ctx-separator'))
                .at(-1);
            if (separator) separator.style.display = 'block';
        }
    }

    function _openCtxMenu(card, x, y) {
        _ctxMenu.classList.remove('ctx-condensed');
        _ctxCard = card;
        _ctxReturnKey = _getCtxReturnKey(card);
        _ctxCard.classList.add('ctx-active');


        if (typeof applyI18n === 'function') applyI18n();
        const updateCount = Object.keys(window._pendingExtensionUpdates || {}).length;

        const gameId = card.dataset.gameId || card.dataset.appId || card.dataset.appUrl;
        const isStoreCard = card.dataset.channel === 'stores' || card.closest('#storesGrid') !== null;
        const isYoutube = [card.dataset.gameId, card.dataset.appId]
            .filter(Boolean)
            .some(id => String(id).toLowerCase() === 'youtube');
        const isGpuUpdaterCard = card.dataset.gpuUpdaterCard === 'true';
        const isBluetoothDeviceCard = card.dataset.bluetoothDeviceCard === 'true';
        const isScreenshot = card.dataset.doorpiScreenshotContext === 'true';
        const isHistoryCard = !!card.dataset.historyGameName;
        const isMediaHistoryCard = card.dataset.mediaHistory === 'true';
        _ctxMenu.classList.toggle('gpu-updater-context', isGpuUpdaterCard);
        _ctxMenu.classList.toggle('bluetooth-device-context', isBluetoothDeviceCard);
        _ctxMenu.classList.toggle('screenshot-context', isScreenshot);

        const ctxEditBtn = _ctxMenu.querySelector('#ctxEdit');
        const ctxDeleteBtn = _ctxMenu.querySelector('#ctxDelete');
        const ctxDeleteMediaPermanentBtn = _ctxMenu.querySelector('#ctxDeleteMediaPermanent');
        const ctxScreenshotSeparator = _ctxMenu.querySelector('#ctxScreenshotSeparator');
        const ctxScreenshotShareXBtn = _ctxMenu.querySelector('#ctxScreenshotShareX');
        const ctxScreenshotMoveBtn = _ctxMenu.querySelector('#ctxScreenshotMove');
        const ctxScreenshotDeleteBtn = _ctxMenu.querySelector('#ctxScreenshotDelete');
        if (ctxDeleteMediaPermanentBtn) ctxDeleteMediaPermanentBtn.style.display = 'none';
        if (ctxScreenshotSeparator) ctxScreenshotSeparator.style.display = 'none';
        if (ctxScreenshotShareXBtn) ctxScreenshotShareXBtn.style.display = 'none';
        if (ctxScreenshotMoveBtn) ctxScreenshotMoveBtn.style.display = 'none';
        if (ctxScreenshotDeleteBtn) ctxScreenshotDeleteBtn.style.display = 'none';
        const ctxSharingBtn = _ctxMenu.querySelector('#ctxSharing');
        const ctxRuntimeBtn = _ctxMenu.querySelector('#ctxRuntimeAction');
        const ctxRuntimeText = _ctxMenu.querySelector('#ctxRuntimeActionText');
        const ctxStoreGamepadBtn = _ctxMenu.querySelector('#ctxStoreGamepadControl');
        const ctxStoreGamepadText = _ctxMenu.querySelector('#ctxStoreGamepadControlText');
        const ctxStoreAutoAddBtn = _ctxMenu.querySelector('#ctxStoreAutoAdd');
        const ctxStoreAutoAddText = _ctxMenu.querySelector('#ctxStoreAutoAddText');
        const storeId = card.dataset.appId || card.dataset.id || card.dataset.appUrl || '';
        const isRunning = window.isCardRuntimeRunning?.(card) === true;
        const ctxEditText = ctxEditBtn?.querySelector('[data-i18n], span:last-child');
        if (ctxEditText) ctxEditText.textContent = t('ctxEditName');
        if (ctxRuntimeBtn && ctxRuntimeText) {
            ctxRuntimeBtn.classList.toggle('ctx-danger', isRunning);
            ctxRuntimeText.textContent = isGpuUpdaterCard
                ? 'Abrir'
                : isBluetoothDeviceCard
                ? (card.dataset.paired === 'true' ? t('bluetoothDetails') : t('bluetoothPair'))
                : isStoreCard && !isRunning
                ? (typeof t === 'function' ? t('storeOpenBtn') : 'Abrir')
                : (isRunning
                    ? (typeof t === 'function' ? t('ctxCloseRunning') : 'Fechar')
                    : (typeof t === 'function' ? t('ctxStart') : 'Iniciar'));
            ctxRuntimeBtn.querySelector('.ctx-icon').textContent = isRunning ? '×' : '▶';
        }
        if (ctxStoreGamepadBtn && ctxStoreGamepadText) {
            const disabled = card.dataset.disableGamepadControl === 'true';
            ctxStoreGamepadBtn.style.display = 'none';
            ctxStoreGamepadBtn.classList.toggle('on', !disabled);
            ctxStoreGamepadBtn.querySelector('.ctx-icon').textContent = !disabled ? '\u2713' : '';
            ctxStoreGamepadText.textContent = t('storeDisableGamepadControl');
        }
        if (ctxStoreAutoAddBtn && ctxStoreAutoAddText) {
            if (isStoreCard && typeof postToHost === 'function' && !window._storeAutoAddSettings) {
                postToHost({ action: 'requestStoreAutoAddSettings' });
            }
            const settings = window._storeAutoAddSettings || {};
            const autoAdd = Object.prototype.hasOwnProperty.call(settings, storeId) ? !!settings[storeId] : true;
            ctxStoreAutoAddBtn.style.display = 'none';
            ctxStoreAutoAddBtn.classList.toggle('on', autoAdd);
            ctxStoreAutoAddBtn.querySelector('.ctx-icon').textContent = autoAdd ? '\u2713' : '';
            ctxStoreAutoAddText.textContent = t('storeAutoAddQuickToggle');
        }
        const isBrowserMedia = (card.hasAttribute('data-app-id') || card.closest('#mediaGrid')) &&
            ['browser', 'webview'].includes((card.dataset.appType || 'browser').toLowerCase());

        const dotHtml = updateCount > 0
            ? `<span class="update-dot" style="display:inline-flex; align-items:center; justify-content:center; min-width:18px; height:18px; padding:0 6px 0px 5px; background:#ff4444; color:#fff; font-size:11px; font-weight:800; line-height:0; letter-spacing:0; border-radius:10px; margin-left:8px; box-shadow: 0 0 10px rgba(255,68,68,0.4); flex-shrink:0; box-sizing:border-box;">${updateCount}</span>`
            : '';

        const ctxExtensionsBtn = _ctxMenu.querySelector('#ctxExtensions');

        if (ctxExtensionsBtn) {
            // Recria o conteúdo completo para garantir que o span será inserido
            const btnText = t('manageExtensions');
            ctxExtensionsBtn.innerHTML = `
                <span class="ctx-icon">+</span> 
                <span>${escapeHtml(btnText)}</span>
                ${dotHtml}
            `;
            console.log("DEBUG: innerHTML do botão:", ctxExtensionsBtn.innerHTML);
        }
        let ctxCloseBtn = _ctxMenu.querySelector('#ctxClose');
        if (!ctxCloseBtn) {
            ctxCloseBtn = document.createElement('button');
            ctxCloseBtn.className = 'ctx-item';
            ctxCloseBtn.id = 'ctxClose';
            ctxCloseBtn.innerHTML = `<span class="ctx-icon">↩</span> <span>${t('btnBackLabel')}</span>`;
            ctxCloseBtn.addEventListener('click', _closeCtxMenu);
            _ctxMenu.appendChild(ctxCloseBtn);
        }

        if (isScreenshot) {
            _ctxMenu.querySelectorAll('.ctx-item').forEach(item => item.style.display = 'none');
            _ctxMenu.querySelectorAll('.ctx-separator').forEach(item => item.style.display = 'none');
            if (ctxScreenshotShareXBtn) ctxScreenshotShareXBtn.style.display = 'flex';
            if (ctxScreenshotMoveBtn) ctxScreenshotMoveBtn.style.display = 'flex';
            if (ctxScreenshotDeleteBtn) ctxScreenshotDeleteBtn.style.display = 'flex';
            _ctxMenu.querySelector('#ctxGameName').textContent = [card.dataset.screenshotGameName, card.dataset.screenshotCapturedAt]
                .filter(Boolean).join(' · ');
        } else if (isHistoryCard) {
            if (ctxRuntimeBtn) ctxRuntimeBtn.style.display = 'none';
            if (ctxStoreGamepadBtn) ctxStoreGamepadBtn.style.display = 'none';
            if (ctxStoreAutoAddBtn) ctxStoreAutoAddBtn.style.display = 'none';
            if (ctxEditBtn) {
                ctxEditBtn.style.display = 'flex';
                const text = ctxEditBtn.querySelector('[data-i18n], span:last-child');
                if (text) text.textContent = t('historyContextArtwork');
            }
            if (ctxExtensionsBtn) ctxExtensionsBtn.style.display = 'none';
            if (ctxSharingBtn) ctxSharingBtn.style.display = 'none';
            if (ctxDeleteBtn) {
                ctxDeleteBtn.style.display = 'flex';
                const text = ctxDeleteBtn.querySelector('[data-i18n], span:last-child');
                if (text) text.textContent = t('historyContextDelete');
            }
            ctxCloseBtn.style.display = 'none';
            _ctxMenu.querySelector('#ctxGameName').textContent = card.dataset.historyGameName;
        } else if (isMediaHistoryCard) {
            if (ctxRuntimeBtn) ctxRuntimeBtn.style.display = 'none';
            if (ctxStoreGamepadBtn) ctxStoreGamepadBtn.style.display = 'none';
            if (ctxStoreAutoAddBtn) ctxStoreAutoAddBtn.style.display = 'none';
            if (ctxEditBtn) ctxEditBtn.style.display = 'none';
            if (ctxExtensionsBtn) ctxExtensionsBtn.style.display = 'none';
            if (ctxSharingBtn) ctxSharingBtn.style.display = 'none';
            if (ctxDeleteBtn) {
                ctxDeleteBtn.style.display = 'flex';
                const text = ctxDeleteBtn.querySelector('[data-i18n], span:last-child');
                if (text) text.textContent = t('mediaHistoryDeleteOnly');
            }
            if (ctxDeleteMediaPermanentBtn) {
                ctxDeleteMediaPermanentBtn.style.display = 'flex';
                ctxDeleteMediaPermanentBtn.querySelector('span:last-child').textContent = t('mediaHistoryDeletePermanent');
            }
            ctxCloseBtn.style.display = 'none';
            _ctxMenu.querySelector('#ctxGameName').textContent =
                card.querySelector('.nav-unified-row-copy strong')?.textContent?.trim() || card.dataset.mediaHistoryTitle || '';
        } else if (isBluetoothDeviceCard) {
            if (ctxDeleteMediaPermanentBtn) ctxDeleteMediaPermanentBtn.style.display = 'none';
            if (ctxRuntimeBtn) ctxRuntimeBtn.style.display = 'flex';
            if (ctxStoreGamepadBtn) ctxStoreGamepadBtn.style.display = 'none';
            if (ctxStoreAutoAddBtn) ctxStoreAutoAddBtn.style.display = 'none';
            if (ctxEditBtn) ctxEditBtn.style.display = 'none';
            if (ctxExtensionsBtn) ctxExtensionsBtn.style.display = 'none';
            if (ctxSharingBtn) ctxSharingBtn.style.display = 'none';
            if (ctxDeleteBtn) {
                ctxDeleteBtn.style.display = card.dataset.paired === 'true' ? 'flex' : 'none';
                const text = ctxDeleteBtn.querySelector('[data-i18n], span:last-child');
                if (text) text.textContent = t('bluetoothRemoveDevice');
            }
            ctxCloseBtn.style.display = 'none';
            _ctxMenu.querySelector('#ctxGameName').textContent =
                card.querySelector('.bt-device-copy strong')?.innerText?.trim() || 'Bluetooth';
        } else if (isGpuUpdaterCard) {
            if (ctxDeleteMediaPermanentBtn) ctxDeleteMediaPermanentBtn.style.display = 'none';
            if (ctxRuntimeBtn) ctxRuntimeBtn.style.display = 'flex';
            if (ctxStoreGamepadBtn) ctxStoreGamepadBtn.style.display = 'none';
            if (ctxStoreAutoAddBtn) ctxStoreAutoAddBtn.style.display = 'none';
            if (ctxEditBtn) ctxEditBtn.style.display = 'none';
            if (ctxExtensionsBtn) ctxExtensionsBtn.style.display = 'none';
            if (ctxSharingBtn) ctxSharingBtn.style.display = 'none';
            if (ctxDeleteBtn) {
                ctxDeleteBtn.style.display = 'flex';
                const text = ctxDeleteBtn.querySelector('[data-i18n], span:last-child');
                if (text) text.textContent = 'Remover atualizador';
            }
            ctxCloseBtn.style.display = 'none';
            _ctxMenu.querySelector('#ctxGameName').textContent =
                card.querySelector('.dq-app-name, .nav-gpu-app-name')?.innerText?.trim() || 'Atualizador';
        } else if (isStoreCard) {
            if (ctxDeleteMediaPermanentBtn) ctxDeleteMediaPermanentBtn.style.display = 'none';
            if (ctxRuntimeBtn) ctxRuntimeBtn.style.display = 'flex';
            if (ctxEditBtn) ctxEditBtn.style.display = 'flex';
            if (ctxExtensionsBtn) ctxExtensionsBtn.style.display = 'none';
            if (ctxSharingBtn) ctxSharingBtn.style.display = 'none';
            if (ctxDeleteBtn) ctxDeleteBtn.style.display = 'none';
            ctxCloseBtn.style.display = 'none';
            _ctxMenu.querySelector('#ctxGameName').textContent = card.querySelector('.title, .nav-vertical-card-title')?.innerText?.trim() || '';
        } else if (isYoutube) {
            if (ctxDeleteMediaPermanentBtn) ctxDeleteMediaPermanentBtn.style.display = 'none';
            if (ctxRuntimeBtn) ctxRuntimeBtn.style.display = 'flex';
            if (ctxEditBtn) ctxEditBtn.style.display = 'none';
            if (ctxExtensionsBtn) ctxExtensionsBtn.style.display = isBrowserMedia ? 'flex' : 'none';
            if (ctxSharingBtn) ctxSharingBtn.style.display = isBrowserMedia ? 'flex' : 'none';
            if (ctxDeleteBtn) ctxDeleteBtn.style.display = 'none';
            ctxCloseBtn.style.display = 'flex';
            _ctxMenu.querySelector('#ctxGameName').textContent = t('systemAppLabel');
        } else {
            if (ctxDeleteMediaPermanentBtn) ctxDeleteMediaPermanentBtn.style.display = 'none';
            if (ctxRuntimeBtn) ctxRuntimeBtn.style.display = 'flex';
            if (ctxEditBtn) ctxEditBtn.style.display = 'flex';
            if (ctxExtensionsBtn) ctxExtensionsBtn.style.display = isBrowserMedia ? 'flex' : 'none';
            if (ctxSharingBtn) ctxSharingBtn.style.display = isBrowserMedia ? 'flex' : 'none';
            if (ctxDeleteBtn) {
                ctxDeleteBtn.style.display = 'flex';
                const text = ctxDeleteBtn.querySelector('[data-i18n], span:last-child');
                if (text) text.textContent = t('ctxRemoveGame');
            }
            ctxCloseBtn.style.display = 'none';
            _ctxMenu.querySelector('#ctxGameName').textContent = card.querySelector('.title, .nav-vertical-card-title')?.innerText?.trim() || '';
        }

        const more = _ctxMenu.querySelector('#ctxMoreActions');
        const secondary = ['ctxStoreGamepadControl','ctxStoreAutoAdd','ctxExtensions','ctxSharing','ctxDelete','ctxDeleteMediaPermanent']
            .map(id => _ctxMenu.querySelector('#' + id)).filter(item => item && item.style.display !== 'none');
        _ctxMenu.querySelectorAll('[data-ctx-secondary]').forEach(item => item.removeAttribute('data-ctx-secondary'));
        secondary.forEach(item => item.dataset.ctxSecondary = '');
        const condensed = !isMediaHistoryCard && secondary.length >= 2;
        more.style.display = condensed ? 'flex' : 'none';
        more.setAttribute('aria-expanded','false');
        _ctxMenu.classList.toggle('ctx-condensed', condensed);
        more.onclick = () => {
            _ctxMenu.classList.remove('ctx-condensed');
            more.setAttribute('aria-expanded','true');
            more.style.display = 'none';
            _syncCtxMenuSeparators();
            _ctxMenu.style.top = Math.max(10, Math.min(_ctxMenu.offsetTop, innerHeight - _ctxMenu.offsetHeight - 10)) + 'px';
            secondary[0]?.focus();
        };
        document.getElementById('ctxProfileSaves').style.display =
            card.dataset.gameId && !isStoreCard && !isScreenshot && !isHistoryCard && !card.dataset.appId ? 'flex' : 'none';
        _syncCtxMenuSeparators();
        _ctxMenu.style.display = 'flex';
        requestAnimationFrame(() => {
            const w = _ctxMenu.offsetWidth, h = _ctxMenu.offsetHeight, m = 10;
            _ctxMenu.style.left = Math.min(x, window.innerWidth - w - m) + 'px';
            _ctxMenu.style.top = Math.min(y, window.innerHeight - h - m) + 'px';
            _ctxMenu.classList.add('visible');
            isCtxMenuOpen = true;

            const firstVisibleItem = Array.from(_ctxMenu.querySelectorAll('.ctx-item'))
                .find(item => _isCtxItemVisible(item));
            firstVisibleItem?.focus();
        });
    }
    function _closeCtxMenu(options = {}) {
        const restoreFocus = options.restoreFocus !== false;
        isCtxMenuOpen = false;
        _ctxMenu.classList.remove('visible');

        if (_ctxCard) {
            _ctxCard.classList.remove('ctx-active');
            if (_ctxCard.dataset.doorpiScreenshotContext === 'true')
                window.DoorpiScreenshotGallery?.contextMenuClosed?.(_ctxCard);
        }
        _ctxMenu.classList.remove('screenshot-context');

        setTimeout(() => { if (!_ctxMenu.classList.contains('visible')) _ctxMenu.style.display = 'none'; }, 160);
        const card = _ctxCard;
        const key = _ctxReturnKey;
        _ctxCard = null;
        _ctxReturnKey = null;
        if (restoreFocus) {
            requestAnimationFrame(() => _restoreCtxReturnFocus(card, key));
            setTimeout(() => _restoreCtxReturnFocus(card, key), 180);
        }
    }

    window._ctxMenuOpen = _openCtxMenu;
    window._ctxMenuClose = _closeCtxMenu;

    document.addEventListener('mousedown', e => {
        if (isCtxMenuOpen && !_ctxMenu.contains(e.target)) _closeCtxMenu();
    }, true);

    document.getElementById('ctxEdit').addEventListener('click', () => {
        const card = _ctxCard; _closeCtxMenu({ restoreFocus: false });
        if (!card) return;
        if (card.dataset.historyGameName) {
            window._navMenuEditHistoryArtwork?.(card);
            return;
        }
        openEditGameModal(card);
    });

    document.getElementById('ctxExtensions').addEventListener('click', () => {
        _closeCtxMenu({ restoreFocus: false });
        openExtensionsManager();
    });

    document.getElementById('ctxSharing').addEventListener('click', () => {
        const card = _ctxCard;
        const appId = card?.dataset.appId || card?.dataset.gameId || '';
        _closeCtxMenu({ restoreFocus: false });
        if (appId) window._navMenuOpenAccountSharing?.(appId);
    });

    document.getElementById('ctxScreenshotMove')?.addEventListener('click', () => {
        const id = _ctxCard?.dataset?.screenshotId || '';
        _closeCtxMenu();
        if (id) window.DoorpiScreenshotGallery?.contextAction?.('move', id);
    });

    document.getElementById('ctxScreenshotShareX')?.addEventListener('click', () => {
        const id = _ctxCard?.dataset?.screenshotId || '';
        _closeCtxMenu();
        if (id) window.DoorpiScreenshotGallery?.contextAction?.('share-x', id);
    });

    document.getElementById('ctxScreenshotDelete')?.addEventListener('click', () => {
        const id = _ctxCard?.dataset?.screenshotId || '';
        _closeCtxMenu();
        if (id) window.DoorpiScreenshotGallery?.contextAction?.('delete', id);
    });

    document.getElementById('ctxStoreGamepadControl').addEventListener('click', (event) => {
        event?.preventDefault?.();
        event?.stopPropagation?.();
        const card = _ctxCard;
        if (!card) return;

        const btn = document.getElementById('ctxStoreGamepadControl');
        const storeId = card.dataset.appId || card.dataset.id || card.dataset.appUrl || '';
        const nextDisabled = card.dataset.disableGamepadControl !== 'true';
        card.dataset.disableGamepadControl = String(nextDisabled);
        if (window.AppStore?.mutations?.patchItem && storeId) {
            window.AppStore.mutations.patchItem('stores', storeId, { disableGamepadControl: nextDisabled });
        }
        if (typeof postToHost === 'function' && storeId) {
            postToHost({ action: 'setStoreGamepadControl', storeId, disabled: nextDisabled });
        }

        if (btn) {
            btn.classList.toggle('on', !nextDisabled);
            const icon = btn.querySelector('.ctx-icon');
            if (icon) icon.textContent = !nextDisabled ? '\u2713' : '';
            requestAnimationFrame(() => btn.focus({ preventScroll: true }));
            setTimeout(() => btn.focus({ preventScroll: true }), 80);
        }
    });

    document.getElementById('ctxStoreAutoAdd')?.addEventListener('click', (event) => {
        event?.preventDefault?.();
        event?.stopPropagation?.();
        const card = _ctxCard;
        if (!card) return;

        const btn = document.getElementById('ctxStoreAutoAdd');
        const storeId = card.dataset.appId || card.dataset.id || card.dataset.appUrl || '';
        if (!storeId) return;

        const settings = window._storeAutoAddSettings || {};
        const current = Object.prototype.hasOwnProperty.call(settings, storeId) ? !!settings[storeId] : true;
        const next = !current;

        window._storeAutoAddSettings = window._storeAutoAddSettings || {};
        window._storeAutoAddSettings[storeId] = next;

        if (typeof postToHost === 'function') {
            postToHost({ action: 'setStoreAutoAdd', store: storeId, enabled: next });
        }

        if (btn) {
            btn.classList.toggle('on', next);
            const icon = btn.querySelector('.ctx-icon');
            if (icon) icon.textContent = next ? '\u2713' : '';
            requestAnimationFrame(() => btn.focus({ preventScroll: true }));
            setTimeout(() => btn.focus({ preventScroll: true }), 80);
        }

        document.querySelector('#ctxStoreAutoAdd .ctx-icon').textContent = next ? '\u2713' : '';
    });

    document.getElementById('ctxRuntimeAction').addEventListener('click', event => {
        event?.preventDefault?.();
        event?.stopPropagation?.();
        window._doorpiSuppressPointer?.(360);
        const card = _ctxCard;
        const returnKey = _ctxReturnKey;
        const isRunning = window.isCardRuntimeRunning?.(card) === true;
        _closeCtxMenu({ restoreFocus: false });
        if (!card) return;
        window.resetDoorpiGamepadInputState?.();

        if (card.dataset.gpuUpdaterCard === 'true' || card.dataset.bluetoothDeviceCard === 'true') {
            card.click();
        } else if (isRunning) {
            const isGame = card.dataset.channel === 'games';
            if (isGame) _doorpiGameCloseReturnTarget = { card, key: returnKey };
            else _restoreCtxReturnFocus(card, returnKey);
            postToHost({
                action: 'closeRunningItem',
                id: card.dataset.gameId || card.dataset.appId || card.dataset.id || '',
                url: card.dataset.appUrl || '',
                channel: card.dataset.channel || '',
                appType: card.dataset.appType || ''
            });
        } else {
            card.click();
        }
    });

    document.getElementById('ctxDelete').addEventListener('click', () => {
        const card = _ctxCard; _closeCtxMenu({ restoreFocus: false });
        if (!card) return;
        if (card.dataset.mediaHistory === 'true') {
            postToHost?.({
                action: 'deleteMediaHistory',
                permanent: false,
                appId: card.dataset.mediaHistoryAppId || '',
                contentTitle: card.dataset.mediaHistoryTitle || '',
                creatorName: card.dataset.mediaHistoryCreator || '',
                category: card.dataset.mediaHistoryCategory || '',
                seriesTitle: card.dataset.mediaHistorySeriesTitle || ''
            });
            return;
        }
        if (card.dataset.gpuUpdaterCard === 'true') {
            const updaterId = card.dataset.updaterId || '';
            if (updaterId) postToHost?.({ action: 'removeGpuUpdater', updaterId });
            return;
        }
        if (card.dataset.bluetoothDeviceCard === 'true') {
            window.DoorpiBluetoothUI?.remove?.(card.dataset.deviceId || '');
            return;
        }
        if (card.dataset.historyGameName) {
            window._navMenuDeleteHistory?.(card);
            return;
        }
        _executeDelete(card);
    });

    document.getElementById('ctxDeleteMediaPermanent').addEventListener('click', () => {
        const card = _ctxCard;
        if (!card || card.dataset.mediaHistory !== 'true') return;
        const category = card.dataset.mediaHistoryCategory || '';
        const type = category === 'music' ? t('mediaHistoryTypeMusic')
            : category === 'film-series' ? t('mediaHistoryTypeFilm')
            : category === 'live' ? t('mediaHistoryTypeStreaming')
            : t('mediaHistoryTypeVideo');
        const warning = t('mediaHistoryPermanentWarning', type);
        _openMediaPermanentDialog(warning, () => {
            _closeCtxMenu({ restoreFocus: false });
            postToHost?.({
                action: 'deleteMediaHistory',
                permanent: true,
                appId: card.dataset.mediaHistoryAppId || '',
                contentTitle: card.dataset.mediaHistoryTitle || '',
                creatorName: card.dataset.mediaHistoryCreator || '',
                category,
                seriesTitle: card.dataset.mediaHistorySeriesTitle || ''
            });
        });
    });


    let profileSaveReturnCard;

    document.getElementById('ctxProfileSaves').onclick = () => {
        const card = _ctxCard;
        _closeCtxMenu({ restoreFocus: false });
        openProfileSavePanel(card);
    };

    function openProfileSavePanel(card) {
        const id = card?.dataset.id || card?.dataset.gameId || card?.dataset.launchUrl || card?.dataset.path;
        if (!id) return;
        profileSaveReturnCard = card;
        postToHost({ action: 'profileSavePanel', id });
    }

    window.renderProfileSavePanel = function (data) {
        const previous = document.getElementById('profileSaveDialog');
        if (previous?.open) previous.close();
        previous?.remove();

        const dialog = document.createElement('dialog');
        dialog.id = 'profileSaveDialog';
        dialog.className = 'profile-save-dialog';
        dialog.setAttribute('aria-labelledby', 'profileSaveHeading');
        dialog.setAttribute('aria-describedby', 'profileSaveDescription');
        dialog.innerHTML = `
            <header class="profile-save-heading">
                <span data-save-kicker></span>
                <h2 id="profileSaveHeading"></h2>
                <p id="profileSaveDescription"></p>
            </header>
            <div class="profile-save-details"></div>
            <div class="profile-save-actions"></div>
            <footer class="profile-save-hints">
                <span class="gp-hint-item"><span class="gp-face-btn gp-a" aria-hidden="true">A</span><span data-save-confirm></span></span>
                <span class="gp-hint-item"><span class="gp-face-btn gp-b" aria-hidden="true">B</span><span data-save-back></span></span>
            </footer>`;
        const find = selector => dialog.querySelector(selector);
        const details = find('.profile-save-details');
        const list = find('.profile-save-actions');
        const close = value => dialog.close(value ?? '');
        const send = (action, extra = {}) => postToHost({ action, id: data.id, profile: data.profile, ...extra });
        const addAction = (key, click, { note, danger = false, stamp } = {}) => {
            const button = document.createElement('button');
            button.type = 'button';
            button.className = 'profile-save-action';
            if (danger) button.classList.add('is-danger');
            const copy = document.createElement('span');
            const title = document.createElement('strong');
            title.textContent = stamp ? t(key) + " (" + stamp + ")" : t(key);
            copy.append(title);
            if (note) {
                const caption = document.createElement('small');
                caption.textContent = t(note);
                copy.append(caption);
            }
            button.append(copy);
            button.addEventListener('click', click);
            list.append(button);
        };

        const addDetail = (labelKey, value) => {
            if (!value) return;
            const block = document.createElement('div');
            block.className = 'profile-save-detail';
            const label = document.createElement('span');
            const text = document.createElement('p');
            label.textContent = t(labelKey);
            text.textContent = value;
            block.append(label, text);
            details.append(block);
        };

        find('[data-save-kicker]').textContent = data.name || t('profileSavesTitle');
        find('#profileSaveHeading').textContent = t(data.titleKey || 'profileSavesTitle');
        find('#profileSaveDescription').textContent = t(data.bodyKey || (data.intro ? 'profileSavesIntro'
            : data.folder ? (data.owner ? 'profileSavesActive' : 'profileSavesManaged') : 'profileSavesInactive'));
        find('[data-save-confirm]').textContent = t('hintConfirm');
        find('[data-save-back]').textContent = t('hintBack');
        addDetail('profileSavesFolderLabel', data.folder);
        addDetail('profileSavesTechnicalDetails', data.detail);

        let handingOff = false;
        if (data.ticket) {
            data.choices.forEach((choice, index) => addAction(choice.key, () => close(String(index)), choice));
        } else if (data.intro) {
            addDetail('profileSavesCloudLabel', t('profileSavesCloudNote'));
            addAction('profileSavesContinue', () => send('profileSaveIntroDone'));
            addAction('navBack', () => close());
        } else {
            if (!data.folder) {
                addAction('profileSavesChoose', () => {
                    handingOff = true;
                    close();
                    send('configureGameSaves');
                }, { note: 'profileSavesChooseNote' });
                addAction('profileSavesSearch', () => send('profileSaveSearch'));
            } else {
                addAction("saveReset", () => { handingOff = true; close(); send("resetGameSaves"); }, { danger:true });
                if (data.owner)
                addAction('profileSavesDisable', () => {
                    handingOff = true;
                    close();
                    send('configureGameSaves');
                }, { danger: true });
            }
            addAction('navBack', () => close());
        }

        dialog.addEventListener('cancel', event => { event.preventDefault(); close(); });
        dialog.addEventListener('close', () => {
            if (data.ticket) send('profileSaveAnswer', { ticket: data.ticket, answer: dialog.returnValue });
            dialog.remove();
            if (!handingOff && !data.ticket && !document.getElementById('profileSaveDialog'))
                profileSaveReturnCard?.focus();
        });
        dialog.addEventListener('keydown', event => {
            if (event.key === 'Backspace') {
                event.preventDefault();
                event.stopPropagation();
                close();
                return;
            }
            if (/^Arrow(Up|Down|Left|Right)$/.test(event.key)) {
                event.preventDefault();
                event.stopPropagation();
                if (event.key === 'ArrowUp' || event.key === 'ArrowDown')
                    dialog.moveSaveFocus(event.key === 'ArrowUp' ? -1 : 1);
            }
        });
        dialog.moveSaveFocus = delta => {
            const items = [...list.querySelectorAll('button')];
            const index = items.indexOf(document.activeElement);
            items[Math.max(0, Math.min(items.length - 1, index + delta))]?.focus();
        };
        document.body.append(dialog);
        dialog.showModal();
        list.querySelector('button')?.focus();
    };

    window.showProfileSaveStatus = function (key, detail) {
        let panel = document.getElementById('profileSaveStatus');
        if (!key) { panel?.remove(); return; }
        const text = detail ? t(key, detail) : t(key);
        if (document.getElementById('gameLaunchOverlay')?.classList.contains('doorpi-game-closing')) {
            panel?.remove();
            const status = document.getElementById('overlayStatusText');
            if (status) status.textContent = text;
            return;
        }
        if (!panel) {
            panel = document.createElement('div');
            panel.id = 'profileSaveStatus';
            panel.className = 'profile-save-status';
            panel.innerHTML = '<div role="status"><i aria-hidden="true"></i><span></span></div>';
            document.body.append(panel);
        }
        panel.querySelector('span').textContent = text;
    };
    // ══════════════════════════════════════════════════════════════════════════
    // Deleção
    // ══════════════════════════════════════════════════════════════════════════
    function _executeDelete(card) {
        const id1 = card.dataset.gameId;
        const id2 = card.dataset.appId;
        const id3 = card.dataset.appUrl;

        const searchKeys = [id1, id2, id3].filter(Boolean);
        if (searchKeys.length === 0) return;

        if (searchKeys.some(k => String(k).toLowerCase() === 'youtube')) return;

        const isMedia = card.hasAttribute('data-app-id') || card.closest('#mediaGrid') !== null;

        const allCards = Array.from(document.querySelectorAll('.card, .nav-vertical-card')).filter(c => {
            const cId1 = c.dataset.gameId;
            const cId2 = c.dataset.appId;
            const cId3 = c.dataset.appUrl;
            return searchKeys.some(k => k === cId1 || k === cId2 || k === cId3);
        });

        allCards.forEach(c => {
            if (c.classList.contains('featured')) {
                const grid = c.closest('#gameGrid') || c.closest('#mediaGrid');
                const next = Array.from(grid.querySelectorAll('.card:not(.add-card)')).find(sib => sib !== c);
                if (next) {
                    next.classList.add('featured');
                    const img = next.querySelector('img');
                    if (img) img.src = next.dataset.staticVertical || next.dataset.vertical || next.dataset.staticHorizontal || '';
                    window.syncFeaturedCardArt?.(grid);
                    next._startInteraction?.();
                } else {
                    if (typeof clearHero === 'function') clearHero();
                }
            }

            c.classList.add('removing');
            setTimeout(() => c.remove(), 280);
        });

        const _navCatId = isMedia ? 'media' : 'games';
        [id1, id2, id3].filter(Boolean).forEach(key => {
            window._navMenuRemoveItem?.(_navCatId, key);
        });

        postToHost({
            action: 'deleteGame',
            gameId: id1 || id2,
            isMedia: isMedia
        });
    }

    // ══════════════════════════════════════════════════════════════════════════
    // Edit Modal
    // ══════════════════════════════════════════════════════════════════════════

    let _editCard = null;
    let _editOverlay = null;
    const ARTWORK_CATEGORIES = [
        { key: 'vertical', labelKey: 'artworkCategoryVertical' },
        { key: 'horizontal', labelKey: 'artworkCategoryHorizontal' },
        { key: 'banner', labelKey: 'artworkCategoryBanner' },
        { key: 'logo', labelKey: 'artworkCategoryLogo' }
    ];
    let _artworkWizard = null;

    function artworkLabel(cat) {
        return typeof t === 'function' ? t(cat.labelKey) : cat.key;
    }

    function _artworkPatchFromCategories(images) {
        const patch = {};
        if (images.vertical) {
            patch.vertical = images.vertical;
            patch.staticVertical = '';
        }
        if (images.horizontal) {
            patch.horizontal = images.horizontal;
            patch.staticHorizontal = '';
        }
        if (images.banner) {
            patch.hero = images.banner;
            patch.staticHero = '';
        }
        if (images.logo) {
            patch.logo = images.logo;
            patch.staticLogo = '';
        }
        return patch;
    }

    function openArtworkWizard(card, mode, defaultQuery, options = {}) {
        const requestId = `art_${Date.now()}_${Math.random().toString(16).slice(2)}`;
        const isStore = card.dataset.channel === 'stores' || card.closest('#storesGrid') !== null;
        const isMedia = !isStore && (card.hasAttribute('data-app-id') || card.closest('#mediaGrid') !== null);
        const gameId = card.dataset.gameId || card.dataset.appId || card.dataset.appUrl
            || card.dataset.id || card.dataset.launchUrl || card.dataset.path || '';
        const requestedCategories = Array.isArray(options.categories) ? new Set(options.categories) : null;
        const igdbOnly = mode === 'steamgrid' && !window._doorpiProfile?.HasSteamGridApiKey;
        const categories = ARTWORK_CATEGORIES.filter(cat =>
            (!requestedCategories || requestedCategories.has(cat.key)) &&
            (!igdbOnly || cat.key === 'vertical' || cat.key === 'banner'));
        if (!categories.length) return;
        const state = {
            requestId,
            mode,
            card,
            gameId,
            isMedia,
            isStore,
            categories,
            index: 0,
            query: defaultQuery || card.querySelector('.title')?.innerText?.trim() || '',
            selected: {},
            localPreview: {},
            options,
            focusResultsOnLoad: mode === 'steamgrid'
        };

        const overlay = document.createElement('div');
        overlay.className = 'artwork-wizard-overlay';
        overlay.innerHTML = `
            <div class="artwork-wizard" role="dialog" aria-modal="true">
                <div class="artwork-wizard-head">
                    <h3 class="artwork-wizard-title">${t('artworkWizardTitle')}</h3>
                    <div class="artwork-steps"></div>
                    ${igdbOnly && !isMedia && !isStore && (!requestedCategories || requestedCategories.has('logo') || requestedCategories.has('horizontal'))
                        ? '<p class="artwork-provider-note">' + t('artworkOptionalSteamGrid') + '</p>' : ''}
                </div>
                <div class="artwork-wizard-body">
                    <div class="artwork-status"></div>
                    <div class="artwork-format-shortcuts"></div>
                    <div class="artwork-results"></div>
                    <div class="artwork-search-row">
                        <div class="artwork-search-box">
                            <span class="gp-face-btn gp-y artwork-search-badge">Y</span>
                            <input class="edit-modal-input" id="artworkSearchInput" type="text" autocomplete="off" spellcheck="false" data-nav-right="#artworkSearchBtn" />
                        </div>
                        <button class="modal-btn secondary" id="artworkSearchBtn" data-nav-left="#artworkSearchInput">${t('artworkSearch')}</button>
                    </div>
                    <div class="artwork-actions">
                        <button class="modal-btn secondary artwork-action-btn" id="artworkSkipBtn"><span class="gp-face-btn gp-x">X</span><span class="artwork-skip-label">${t('artworkSkip')}</span></button>
                        <button class="modal-btn cancel artwork-action-btn" id="artworkCancelBtn"><span class="gp-face-btn gp-b">B</span><span>${t('btnCancel')}</span></button>
                        <span></span>
                    </div>
                </div>
            </div>`;
        document.body.appendChild(overlay);

        state.overlay = overlay;
        _artworkWizard = state;

        const searchInput = overlay.querySelector('#artworkSearchInput');
        if (searchInput) {
            searchInput._doorpiVkbReturnFocus = searchInput;
            searchInput._doorpiVkbCallbacks = {
                onCancel: () => requestAnimationFrame(() => searchInput.focus({ preventScroll: true })),
                onEnter: () => {
                    overlay.querySelector('#artworkSearchBtn')?.click();
                    requestAnimationFrame(() => searchInput.focus({ preventScroll: true }));
                }
            };
        }

        const renderSteps = () => {
            overlay.querySelector('.artwork-steps').innerHTML = categories.map((cat, i) =>
                `<div class="artwork-step ${i === state.index ? 'active' : ''} ${i < state.index ? 'done' : ''}">${artworkLabel(cat)}</div>`
            ).join('');
        };

        const formatArtworkBytes = value => {
            const bytes = Math.max(0, Number(value) || 0);
            if (bytes < 1024) return `${Math.round(bytes)} B`;
            if (bytes < 1024 * 1024) return `${(bytes / 1024).toFixed(1)} KB`;
            return `${(bytes / (1024 * 1024)).toFixed(1)} MB`;
        };

        const showProgressPanel = () => {
            state.isApplying = true;
            overlay.querySelector('.artwork-format-shortcuts').replaceChildren();
            renderSteps();
            const results = overlay.querySelector('.artwork-results');
            results.className = 'artwork-results is-progress';
            results.innerHTML = `
                <div class="artwork-progress-panel" role="status" aria-live="polite">
                    <div class="artwork-progress-icon is-processing">
                        <svg viewBox="0 0 24 24" aria-hidden="true">
                            <path d="M12 3v12m0 0 4-4m-4 4-4-4"></path>
                            <path d="M5 19h14"></path>
                        </svg>
                    </div>
                    <div class="artwork-progress-title">${t('artworkDownloading')}</div>
                    <div class="artwork-progress-category">${t('artworkStartingDownload')}</div>
                    <div class="artwork-progress-track is-indeterminate">
                        <div class="artwork-progress-fill"></div>
                    </div>
                    <div class="artwork-progress-detail"></div>
                </div>`;
            overlay.querySelector('.artwork-search-row').style.display = 'none';
            overlay.querySelector('.artwork-actions').style.display = 'none';
            overlay.querySelector('.artwork-status').textContent = t('artworkApplying');
        };

        const setProgressComplete = () => {
            const icon = overlay.querySelector('.artwork-progress-icon');
            const title = overlay.querySelector('.artwork-progress-title');
            const category = overlay.querySelector('.artwork-progress-category');
            const track = overlay.querySelector('.artwork-progress-track');
            const fill = overlay.querySelector('.artwork-progress-fill');
            icon?.classList.remove('is-processing');
            icon?.classList.add('is-complete');
            if (icon) {
                icon.innerHTML = `<svg viewBox="0 0 24 24" aria-hidden="true"><path d="m5 12 4.5 4.5L19 7"></path></svg>`;
            }
            if (title) title.textContent = t('artworkReady');
            if (category) category.textContent = t('artworkReadyHint');
            track?.classList.remove('is-indeterminate');
            if (fill) fill.style.width = '100%';
            overlay.querySelector('.artwork-progress-detail').textContent = '';
            overlay.querySelector('.artwork-status').textContent = '';
        };

        const finish = () => {
            const images = {};
            for (const cat of categories) {
                if (state.selected[cat.key]) images[cat.key] = state.selected[cat.key];
            }
            if (Object.keys(images).length === 0) {
                close();
                return;
            }
            if (options.clientOnly === true) {
                options.onApplied?.(images);
                close();
                return;
            }
            if (mode === 'steamgrid') showProgressPanel();
            postToHost({
                action: options.applyAction || 'applyArtworkSelection',
                requestId,
                gameId: options.gameId || gameId,
                gameName: options.gameName || card.dataset.name
                    || card.querySelector('.title')?.textContent?.trim() || '',
                isMedia,
                isStore,
                localFiles: mode === 'local',
                images
            });
            if (mode !== 'steamgrid')
                overlay.querySelector('.artwork-status').textContent = t('artworkApplying');
        };

        const next = () => {
            state.index += 1;
            if (state.index >= categories.length) {
                finish();
                return;
            }
            render();
        };

        const close = () => {
            if (state.preparationTimer) {
                clearTimeout(state.preparationTimer);
                state.preparationTimer = null;
            }
            overlay.remove();
            if (_artworkWizard === state) _artworkWizard = null;
            const returnedHome = state.committed && options.onCommittedClose?.() === true;
            if (!returnedHome && options.returnFocus?.isConnected)
                requestAnimationFrame(() => options.returnFocus.focus?.({ preventScroll: true }));
        };

        const renderLocal = (cat) => {
            const preview = state.localPreview[cat.key] || '';
            overlay.querySelector('.artwork-results').innerHTML = `
                <div class="artwork-local-panel">
                    <div class="artwork-local-title">${artworkLabel(cat)}</div>
                    <div class="artwork-local-hint">${t('artworkLocalHint')}</div>
                    ${preview ? `<img class="artwork-local-preview" src="${preview}" />` : ''}
                    <div class="artwork-local-controls">
                        <button class="modal-btn secondary artwork-pick-btn" id="artworkPickLocalBtn" data-nav-right="#artworkClearLocalBtn" data-nav-down="#artworkSkipBtn">${t('artworkSelectImage')}</button>
                        ${preview ? `<button class="modal-btn artwork-clear-btn" id="artworkClearLocalBtn" aria-label="${t('artworkClearImage')}" data-nav-left="#artworkPickLocalBtn" data-nav-down="#artworkCancelBtn">X</button>` : ''}
                    </div>
                </div>`;
            overlay.querySelector('#artworkPickLocalBtn')?.addEventListener('click', () => {
                window._doorpiSuppressNativeDialogPointer?.(900);
                postToHost({
                    action: 'pickArtworkImage',
                    requestId,
                    category: cat.key,
                    dialogTitle: t('artworkSelectImage'),
                    dialogFilter: t('artworkImageFilter')
                });
            });
            overlay.querySelector('#artworkClearLocalBtn')?.addEventListener('click', () => {
                delete state.selected[cat.key];
                delete state.localPreview[cat.key];
                render();
            });
        };

        const renderSteamGrid = (cat) => {
            const results = overlay.querySelector('.artwork-results');
            results.innerHTML = '';
            results.scrollTop = 0;
            overlay.querySelector('.artwork-status').textContent = t('artworkSearching', state.query, artworkLabel(cat));
            state.focusResultsOnLoad = true;
            state.searchId = crypto.randomUUID();
            postToHost({ action: 'searchSteamGridArtwork', requestId: state.searchId, query: state.query, category: cat.key });
        };

        const renderUrl = (cat) => {
            overlay.querySelector('.artwork-results').innerHTML = `
                <div class="artwork-local-panel">
                    <div class="artwork-local-title">${artworkLabel(cat)}</div>
                    <div class="artwork-local-hint">${t('historyArtworkUrlHint')}</div>
                    <div class="artwork-url-controls">
                        <input class="edit-modal-input" id="historyArtworkUrlInput" type="url" data-vkb-disabled="true" autocomplete="off" spellcheck="false" />
                        <button class="modal-btn secondary" id="historyArtworkUrlNext">${t('artworkNext')}</button>
                        <div class="artwork-url-actions">
                            <button class="modal-btn secondary" id="historyArtworkUrlPaste" type="button">${t('imageUrlPaste')}</button>
                            <button class="modal-btn secondary" id="historyArtworkUrlBrowser" type="button">${t('imageUrlOpenBrowser')}</button>
                        </div>
                    </div>
                </div>`;
            const input = overlay.querySelector('#historyArtworkUrlInput');
            const applyUrl = () => {
                const value = input?.value?.trim() || '';
                if (!/^https?:\/\//i.test(value)) return;
                state.selected[cat.key] = value;
                next();
            };
            overlay.querySelector('#historyArtworkUrlPaste')?.addEventListener('click', () => {
                postToHost({ action: 'readClipboard' });
            });
            overlay.querySelector('#historyArtworkUrlBrowser')?.addEventListener('click', () => {
                postToHost({ action: 'openImageBrowserCapture', target: 'historyArtwork' });
            });
            overlay.querySelector('#historyArtworkUrlNext')?.addEventListener('click', applyUrl);
            input?.addEventListener('keydown', event => {
                if (event.key !== 'Enter') return;
                event.preventDefault();
                applyUrl();
            });
            requestAnimationFrame(() => input?.focus({ preventScroll: true }));
        };

        const render = () => {
            overlay.querySelector('.artwork-format-shortcuts').replaceChildren();
            const cat = categories[state.index];
            renderSteps();
            const results = overlay.querySelector('.artwork-results');
            results.className = mode === 'local' || mode === 'url' ? 'artwork-results is-local' : `artwork-results is-${cat.key}`;
            overlay.querySelector('#artworkSearchInput').value = state.query;
            overlay.querySelector('.artwork-search-row').style.display = mode === 'steamgrid' ? 'grid' : 'none';
            overlay.querySelector('#artworkSkipBtn .artwork-skip-label').textContent = mode === 'local' || mode === 'url'
                ? t('artworkNext')
                : t('artworkSkip');
            overlay.querySelector('.artwork-status').textContent = `${artworkLabel(cat)}`;
            if (mode === 'local') renderLocal(cat);
            else if (mode === 'url') renderUrl(cat);
            else renderSteamGrid(cat);
            if (mode === 'local') {
                const clearBtn = overlay.querySelector('#artworkClearLocalBtn');
                overlay.querySelector('#artworkSkipBtn')?.setAttribute('data-nav-up', '#artworkPickLocalBtn');
                overlay.querySelector('#artworkCancelBtn')?.setAttribute('data-nav-up', clearBtn ? '#artworkClearLocalBtn' : '#artworkPickLocalBtn');
            } else {
                overlay.querySelector('#artworkSkipBtn')?.removeAttribute('data-nav-up');
                overlay.querySelector('#artworkCancelBtn')?.removeAttribute('data-nav-up');
            }
        };

        overlay.querySelector('#artworkSearchBtn').addEventListener('click', () => {
            state.query = overlay.querySelector('#artworkSearchInput').value.trim() || state.query;
            render();
        });
        overlay.querySelector('#artworkSearchInput').addEventListener('keydown', e => {
            if (e.key === 'Enter') {
                e.preventDefault();
                overlay.querySelector('#artworkSearchBtn')?.click();
            }
        });
        overlay.querySelector('#artworkSkipBtn').addEventListener('click', next);
        overlay.querySelector('#artworkCancelBtn').addEventListener('click', () => {
            if (!state.isApplying) close();
        });
        overlay.addEventListener('mousedown', e => {
            if (e.target === overlay && !state.isApplying) close();
        });
        overlay.addEventListener('keydown', e => {
            if (e.key === 'Escape' && !state.isApplying) close();
        });

        state.renderResults = (category, images) => {
            if (!_artworkWizard || _artworkWizard.requestId !== requestId) return;
            const cat = categories[state.index];
            if (!cat || cat.key !== category) return;
            const artworks = (Array.isArray(images) ? images : [])
                .map(image => typeof image === 'string'
                    ? { url: image, thumb: image, animated: false }
                    : {
                        url: image?.Url || image?.url || '',
                        thumb: image?.Thumb || image?.thumb || image?.Url || image?.url || '',
                        width: Number(image?.Width || 0),
                        height: Number(image?.Height || 0),
                        animated: image?.IsAnimated === true || image?.isAnimated === true
                    })
                .filter(image => image.url && image.thumb);
            overlay.querySelector('.artwork-status').textContent = artworks.length
                ? t('artworkFound', artworks.length, state.query)
                : t('artworkNoneFound', state.query);
            const results = overlay.querySelector('.artwork-results');
            results.scrollTop = 0;
            const choice = artwork => {
                const media = artwork.animated
                    ? `<video src="${escapeHtml(artwork.thumb)}" autoplay muted loop playsinline preload="metadata" aria-hidden="true"></video>`
                    : `<img src="${escapeHtml(artwork.thumb)}" loading="lazy" decoding="async" />`;
                return `<button class="artwork-choice ${cat.key} ${artwork.url.startsWith('https://images.igdb.com/') ? 'igdb' : ''}" type="button" data-url="${escapeHtml(artwork.url)}">${media}</button>`;
            };
            if (cat.key === 'banner') {
                const groups = new Map();
                for (const art of artworks) {
                    const ratio = art.height ? art.width / art.height : 0;
                    const label = ratio > 2.2 ? t('bannerPanoramic') : t('bannerFull');
                    if (!groups.has(label)) groups.set(label, []);
                    groups.get(label).push(art);
                }
                const shortcuts = overlay.querySelector('.artwork-format-shortcuts');
                shortcuts.replaceChildren();
                results.innerHTML = Array.from(groups, ([label, items]) =>
                    '<h4 class="artwork-format-heading">' + escapeHtml(label) + '</h4>' + items.map(choice).join('')
                ).join('');
                if (groups.size > 1) {
                    for (const heading of results.querySelectorAll('.artwork-format-heading')) {
                        const shortcut = document.createElement('button');
                        shortcut.type = 'button';
                        shortcut.className = 'modal-btn secondary';
                        shortcut.textContent = heading.textContent;
                        shortcut.onclick = () => {
                            heading.nextElementSibling.focus({preventScroll:true});
                            results.scrollBy({top:heading.getBoundingClientRect().top - results.getBoundingClientRect().top - 8, behavior:'instant'});
                        };
                        shortcuts.append(shortcut);
                    }
                }
            } else results.innerHTML = artworks.map(choice).join('');
            results.querySelectorAll('.artwork-choice').forEach((button) => {
                const art = artworks.find(item => item.url === button.dataset.url);
                const caption = document.createElement('span');
                caption.className = 'artwork-dimensions';
                button.append(caption);
                if (art.width && art.height) caption.textContent = art.width + ' × ' + art.height;
                else {
                    const img = button.querySelector('img');
                    const showRatio = () => {
                        if (!img?.naturalHeight) return;
                        const ratio = img.naturalWidth / img.naturalHeight;
                        caption.textContent = Math.abs(ratio - 16 / 9) < .03 ? '16:9' : ratio.toFixed(2) + ':1';
                    };
                    img?.addEventListener('load', showRatio, {once:true});
                    showRatio();
                }
            });
            overlay.querySelectorAll('.artwork-choice').forEach(btn => {
                btn.addEventListener('click', () => {
                    state.selected[cat.key] = btn.dataset.url;
                    next();
                });
            });
            if (state.focusResultsOnLoad) {
                state.focusResultsOnLoad = false;
                requestAnimationFrame(() => {
                    const firstChoice = overlay.querySelector('.artwork-format-shortcuts button, .artwork-choice');
                    if (!firstChoice) {
                        overlay.querySelector('#artworkSearchInput')?.focus({ preventScroll: true });
                        return;
                    }
                    firstChoice.focus({ preventScroll: true });
                    results.scrollTop = 0;
                });
            }
        };

        state.pickLocal = (category, path, preview) => {
            if (!_artworkWizard || _artworkWizard.requestId !== requestId) return;
            state.selected[category] = path;
            state.localPreview[category] = preview;
            render();
        };

        state.downloadProgress = data => {
            if (data?.requestId !== requestId || !state.isApplying) return;
            const categoryKey = String(data.category || '');
            const category = categories.find(item => item.key === categoryKey);
            const received = Math.max(0, Number(data.receivedBytes) || 0);
            const total = Math.max(0, Number(data.totalBytes) || 0);
            const percent = total > 0
                ? Math.max(0, Math.min(100, received / total * 100))
                : null;
            const title = overlay.querySelector('.artwork-progress-title');
            const categoryEl = overlay.querySelector('.artwork-progress-category');
            const track = overlay.querySelector('.artwork-progress-track');
            const fill = overlay.querySelector('.artwork-progress-fill');
            const detail = overlay.querySelector('.artwork-progress-detail');

            if (title) title.textContent = t('artworkDownloading');
            if (categoryEl) {
                categoryEl.textContent = t(
                    'artworkDownloadingCategory',
                    category ? artworkLabel(category) : categoryKey
                );
            }
            track?.classList.toggle('is-indeterminate', percent === null);
            if (fill && percent !== null) fill.style.width = `${percent.toFixed(2)}%`;
            if (detail) {
                detail.textContent = total > 0
                    ? `${formatArtworkBytes(received)} / ${formatArtworkBytes(total)} · ${Math.round(percent)}%`
                    : formatArtworkBytes(received);
            }
        };

        state.applied = (data) => {
            const images = data?.images || data || {};
            if (typeof options.onApplied === 'function') {
                options.onApplied(images || {});
                close();
                return;
            }
            if (state.isApplying && Object.keys(images || {}).length === 0) {
                state.isApplying = false;
                const icon = overlay.querySelector('.artwork-progress-icon');
                icon?.classList.remove('is-processing');
                if (icon) {
                    icon.innerHTML = `<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M7 7l10 10M17 7 7 17"></path></svg>`;
                }
                overlay.querySelector('.artwork-progress-title').textContent =
                    t('artworkDownloadFailed');
                overlay.querySelector('.artwork-progress-category').textContent =
                    t('artworkDownloadFailedHint');
                overlay.querySelector('.artwork-progress-track').style.display = 'none';
                overlay.querySelector('.artwork-progress-detail').textContent = '';
                const actions = overlay.querySelector('.artwork-actions');
                actions.style.display = 'grid';
                overlay.querySelector('#artworkSkipBtn').style.display = 'none';
                overlay.querySelector('#artworkCancelBtn').style.display = 'inline-flex';
                overlay.querySelector('.artwork-status').textContent = '';
                requestAnimationFrame(() =>
                    overlay.querySelector('#artworkCancelBtn')?.focus({ preventScroll: true }));
                return;
            }
            const patch = _artworkPatchFromCategories(images || {});
            state.committed = Object.keys(patch).length > 0;
            const channel = isStore ? 'stores' : (isMedia ? 'media' : 'games');
            window.AppStore?.mutations?.patchItem(channel, gameId, patch);
            const pending = Array.isArray(data?.pendingStaticTypes)
                ? data.pendingStaticTypes.filter(Boolean)
                : [];
            if (pending.length) {
                state.pendingStaticTypes = new Set(pending);
                const title = overlay.querySelector('.artwork-progress-title');
                const category = overlay.querySelector('.artwork-progress-category');
                const track = overlay.querySelector('.artwork-progress-track');
                if (title) title.textContent = t('artworkPreparing');
                if (category) category.textContent = t('artworkExtractingFrame');
                track?.classList.add('is-indeterminate');
                overlay.querySelector('.artwork-progress-detail').textContent = '';
                overlay.querySelector('.artwork-status').textContent = '';
                return;
            }
            if (state.isApplying) {
                setProgressComplete();
                setTimeout(close, 650);
            } else {
                close();
            }
        };

        state.staticSaved = (data) => {
            if (!state.pendingStaticTypes ||
                String(data?.gameId || '').toLowerCase() !== String(gameId).toLowerCase())
                return;
            state.pendingStaticTypes.delete(data.imageType);
            const detail = overlay.querySelector('.artwork-progress-detail');
            if (detail && state.pendingStaticTypes.size > 0) {
                detail.textContent = t('artworkFramesRemaining', state.pendingStaticTypes.size);
            }
            if (state.pendingStaticTypes.size === 0) {
                setProgressComplete();
                setTimeout(close, 650);
            }
        };

        render();
        requestAnimationFrame(() => {
            const first = mode === 'steamgrid'
                ? overlay.querySelector('.artwork-results')
                : overlay.querySelector('#artworkPickLocalBtn');
            first?.focus?.();
        });
    }

    window._artworkWizardHandleResults = data => { if (_artworkWizard?.searchId === data.requestId) _artworkWizard.renderResults(data.category, data.images || []); };
    window.openDoorpiArtworkWizard = openArtworkWizard;
    window._artworkWizardHandlePicked = data => _artworkWizard?.pickLocal?.(data.category, data.path, data.preview);
    window._artworkWizardHandleApplied = data => _artworkWizard?.applied?.(data);
    window._artworkWizardHandleDownloadProgress = data => _artworkWizard?.downloadProgress?.(data);
    window._artworkWizardHandleStaticSaved = data => _artworkWizard?.staticSaved?.(data);
    window._artworkWizardIsOpen = () => !!_artworkWizard?.overlay;
    window._artworkWizardHandleClipboard = value => {
        if (!_artworkWizard?.overlay || _artworkWizard.mode !== 'url') return false;
        const input = _artworkWizard.overlay.querySelector('#historyArtworkUrlInput');
        if (!input) return false;
        input.value = String(value || '').trim();
        input.dispatchEvent(new Event('input', { bubbles: true }));
        requestAnimationFrame(() => _artworkWizard?.overlay?.querySelector('#historyArtworkUrlNext')?.focus({ preventScroll: true }));
        return true;
    };
    window._artworkWizardSetUrl = value => window._artworkWizardHandleClipboard?.(value);
    window._artworkWizardFocusUrl = () => {
        const input = _artworkWizard?.overlay?.querySelector('#historyArtworkUrlInput');
        input?.focus?.({ preventScroll: true });
    };
    window._artworkWizardShortcut = action => {
        if (!_artworkWizard?.overlay) return false;
        const overlay = _artworkWizard.overlay;
        if (action === 'confirm') {
            const active = document.activeElement;
            if (!active || !overlay.contains(active)) return false;
            if (active.tagName === 'INPUT' && active.dataset.vkbDisabled !== 'true') window._vkbOpen?.(active);
            else active.click?.();
            return true;
        }
        if (action === 'search') {
            const input = overlay.querySelector('#artworkSearchInput');
            if (!input || input.offsetParent === null) return false;
            input.focus({ preventScroll: true });
            requestAnimationFrame(() => window._vkbOpen?.(input));
            return true;
        }
        if (action === 'skip') {
            overlay.querySelector('#artworkSkipBtn')?.click();
            return true;
        }
        if (action === 'cancel') {
            if (_artworkWizard.isApplying) return true;
            overlay.querySelector('#artworkCancelBtn')?.click();
            return true;
        }
        return false;
    };
    window._artworkWizardClose = () => {
        if (!_artworkWizard?.overlay) return false;
        if (_artworkWizard.isApplying) return true;
        _artworkWizard.overlay.remove();
        _artworkWizard = null;
        return true;
    };

    window.openDoorpiHistoryArtworkPicker = function (card, item, onApplied) {
        if (!card || !item?.Name) return;
        const overlay = document.createElement('div');
        overlay.className = 'artwork-wizard-overlay';
        overlay.innerHTML = `
            <div class="artwork-wizard history-artwork-source-dialog" role="dialog" aria-modal="true">
                <div class="artwork-wizard-head">
                    <h3 class="artwork-wizard-title">${t('historyArtworkTitle')}</h3>
                    <p class="history-artwork-source-subtitle">${t('historyArtworkSourceHint')}</p>
                </div>
                <div class="artwork-wizard-body">
                    <div class="history-artwork-source-grid">
                        <button class="history-artwork-source-card" id="historyArtworkSteamGrid" type="button">
                            <strong>${t('artworkInternet')}</strong>
                            <span>${t('historyArtworkSteamGridDesc')}</span>
                        </button>
                        <button class="history-artwork-source-card" id="historyArtworkUrl" type="button">
                            <strong>${t('profilePhotoExternalUrl')}</strong>
                            <span>${t('historyArtworkUrlDesc')}</span>
                        </button>
                    </div>

                    <div class="history-artwork-source-actions"><button class="modal-btn cancel" id="artworkCancelBtn">${t('btnCancel')}</button></div>
                </div>
            </div>`;
        document.body.appendChild(overlay);
        const closeSource = (restoreFocus = true) => {
            overlay.remove();
            if (_artworkWizard?.overlay === overlay) _artworkWizard = null;
            if (restoreFocus && card.isConnected)
                requestAnimationFrame(() => card.focus?.({ preventScroll: true }));
        };
        const openMode = mode => {
            closeSource(false);
            openArtworkWizard(card, mode, item.Name, {
                categories: ['vertical', 'horizontal', 'banner'],
                applyAction: 'applyHistoryArtworkSelection',
                gameName: item.Name,
                gameId: item.Id || '',
                returnFocus: card,
                onApplied
            });
        };
        _artworkWizard = { overlay, sourceOnly: true };
        overlay.querySelector('#historyArtworkSteamGrid')?.addEventListener('click', () => openMode('steamgrid'));
        overlay.querySelector('#historyArtworkUrl')?.addEventListener('click', () => openMode('url'));
        overlay.querySelector('#artworkCancelBtn')?.addEventListener('click', () => closeSource(true));
        overlay.addEventListener('mousedown', event => { if (event.target === overlay) closeSource(); });
        requestAnimationFrame(() => overlay.querySelector('button:not(:disabled)')?.focus({ preventScroll: true }));
    };

    function openEditGameModal(card) {
        const editingProfile = window._doorpiCurrentUserId;
        const editingSession = typeof _doorpiSessionTransitionVersion === 'undefined' ? 0 : _doorpiSessionTransitionVersion;
        const ownsSession = () => editingProfile === window._doorpiCurrentUserId &&
            editingSession === (typeof _doorpiSessionTransitionVersion === 'undefined' ? 0 : _doorpiSessionTransitionVersion);
        ensureDoorpiOverlayStyles();
        window.stopHomeFeatureTrailer?.();

        const currentName = card.querySelector('.title')?.innerText?.trim() ||
            card.querySelector('.nav-vertical-card-title')?.innerText?.trim() || '';
        _editCard = card;

        const gameId = card.dataset.gameId || card.dataset.appId || card.dataset.appUrl;

        // 🔹 DETECÇÃO INFALÍVEL DE MÍDIA PARA TÍTULOS DINÂMICOS 🔹
        const isStoreCard = card.dataset.channel === 'stores' || card.closest('#storesGrid') !== null;
        const isMediaTabActive = typeof window.getCurrentHomeTab === 'function' && window.getCurrentHomeTab() === 'media';
        const isMediaCard = !isStoreCard && (card.hasAttribute('data-app-id') ||
            card.closest('#mediaGrid') !== null ||
            card.dataset.channel === 'media' || (!card.dataset.channel && !card.dataset.gameId && isMediaTabActive));

        // Textos Dinâmicos Baseados no Tipo
        const modalTitle = isStoreCard
            ? (typeof t === 'function' ? t('editStoreTitle', 'Editar Loja') : 'Editar Loja')
            : isMediaCard
            ? (typeof t === 'function' ? t('editAppTitle', 'Editar App') : 'Editar App')
            : (typeof t === 'function' ? t('editGameTitle', 'Editar Jogo') : 'Editar Jogo');

        const modalSubtitle = isStoreCard
            ? (typeof t === 'function' ? t('editStoreSubtitle', 'Altere apenas as artes desta loja.') : 'Altere apenas as artes desta loja.')
            : isMediaCard
            ? (typeof t === 'function' ? t('editAppSubtitle', 'Ajuste os detalhes deste aplicativo.') : 'Ajuste os detalhes deste aplicativo.')
            : (typeof t === 'function' ? t('editGameSubtitle', 'Ajuste os detalhes deste jogo.') : 'Ajuste os detalhes deste jogo.');


        const appType = card.dataset.appType || 'browser';
        const normalizedAppType = appType.toLowerCase();
        const canManageBrowser = isMediaCard && appType !== 'browser' ? false : (isMediaCard && appType !== 'exe');
        const canManageSharing = isMediaCard && ['browser', 'webview'].includes(normalizedAppType);
        const isSharedFromOther = card.dataset.sharedFromOther === 'true';

        const isExeApp = isMediaCard && normalizedAppType === 'exe';
        const isWebApp = isMediaCard && ['browser', 'webview'].includes(normalizedAppType);
        const libraryChannel = isMediaCard ? 'media' : 'games';
        const libraryItemId = isMediaCard ? (card.dataset.appId || gameId || '') : (card.dataset.id || gameId || '');
        const canConfigureMediaHistory = isWebApp && !isSharedFromOther &&
            String(libraryItemId || '').toLowerCase() !== 'doorpi-browser';
        const libraryItem = !isStoreCard
            ? window.AppStore?.queries?.getItem?.(libraryChannel, libraryItemId)
            : null;
        const canEditLaunchCommand = !isStoreCard && (!isMediaCard || isExeApp);
        const canEditWebUrl = isWebApp && !isSharedFromOther;
        const canEditLaunchTarget = canEditLaunchCommand || canEditWebUrl;
        const defaultLaunchTarget = isMediaCard
            ? (libraryItem?.url || card.dataset.appUrl || '')
            : (libraryItem?.launchUrl || card.dataset.launchUrl || libraryItem?.path || card.dataset.path || gameId || '');
        const currentLaunchTarget = canEditLaunchTarget
            ? (canEditWebUrl ? defaultLaunchTarget : (libraryItem?.launchCommand || card.dataset.launchCommand || defaultLaunchTarget))
            : '';
        const storeIdForSettings = isStoreCard ? (card.dataset.appId || card.dataset.id || card.dataset.appUrl || '') : '';
        if (isStoreCard && typeof postToHost === 'function' && !window._storeAutoAddSettings) {
            postToHost({ action: 'requestStoreAutoAddSettings' });
        }
        const storeAutoAddSettings = window._storeAutoAddSettings || {};
        const storeAutoAdd = isStoreCard
            ? (Object.prototype.hasOwnProperty.call(storeAutoAddSettings, storeIdForSettings) ? !!storeAutoAddSettings[storeIdForSettings] : true)
            : false;
        const contextArt = card.dataset.staticVertical || card.dataset.vertical || '';
        const currentTrailerSource = libraryItem?.trailerSource || card.dataset.trailerSource || '';
        const currentTrailerType = libraryItem?.trailerType || card.dataset.trailerType || '';
        let pendingTrailerSource = currentTrailerSource;
        let pendingTrailerType = currentTrailerType;
        const validMediaHistoryCategories = new Set(['auto', 'music', 'video-live', 'film-series', 'disabled']);
        const storedMediaHistoryCategory = libraryItem?.mediaHistoryCategory || card.dataset.mediaHistoryCategory || 'auto';
        const currentMediaHistoryCategory = validMediaHistoryCategories.has(storedMediaHistoryCategory)
            ? storedMediaHistoryCategory
            : 'auto';
        let pendingMediaHistoryCategory = currentMediaHistoryCategory;

        const sharedWithNames = (() => {
            try { return JSON.parse(card.dataset.sharedWithUserNames || '[]'); } catch { return []; }
        })();
        const shareSummary = isSharedFromOther
            ? (typeof t === 'function' ? t('sharedByInfo', escapeHtml(card.dataset.sharedFromName || 'outro')) : `Compartilhado por ${escapeHtml(card.dataset.sharedFromName || 'outro')}`)
            : (card.dataset.shareMode === 'all'
                ? (typeof t === 'function' ? t('shareModeAll') : 'Público')
                : (card.dataset.shareMode === 'user' && sharedWithNames.length ? sharedWithNames.join(', ') : (typeof t === 'function' ? t('shareModePrivate') : 'Separado por usuário')));

        // ── Geração dos novos Botões em Grid ──
        const svgShare = `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.5"><circle cx="18" cy="5" r="3"/><circle cx="6" cy="12" r="3"/><circle cx="18" cy="19" r="3"/><path d="M8.6 10.6l6.8-4.2M8.6 13.4l6.8 4.2"/></svg>`;
        const svgExt = `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.5"><path d="M21 16V8a2 2 0 0 0-1-1.73l-7-4a2 2 0 0 0-2 0l-7 4A2 2 0 0 0 3 8v8a2 2 0 0 0 1 1.73l7 4a2 2 0 0 0 2 0l7-4A2 2 0 0 0 21 16z"/><polyline points="3.27 6.96 12 12.01 20.73 6.96"/><line x1="12" y1="22.08" x2="12" y2="12"/></svg>`;

        const sharingBtnHtml = canManageSharing ? `
            <button class="edit-shortcut-card" id="editSharingBtn" type="button" tabindex="0">
                <div class="edit-shortcut-icon">${svgShare}</div>
                <div class="edit-shortcut-info">
                    <h4>${typeof t === 'function' ? t('accountSharingLabel', 'Contas e Acesso') : 'Contas e Acesso'}</h4>
                    <p>${escapeHtml(shareSummary)}</p>
                </div>
            </button>
        ` : '';

        const extensionsBtnHtml = canManageBrowser ? `
            <button class="edit-shortcut-card" id="editExtensionsBtn" type="button" tabindex="0">
                <div class="edit-shortcut-icon">${svgExt}</div>
                <div class="edit-shortcut-info">
                    <h4>${typeof t === 'function' ? t('manageExtensions', 'Extensões') : 'Extensões'}</h4>
                    <p>${typeof t === 'function' ? t('manageExtensionsDesc', 'Gerenciar plugins nativos') : 'Gerenciar plugins nativos'}</p>
                </div>
            </button>
        ` : '';

        const savesButton = !isMediaCard && !isStoreCard
            ? `<button class="edit-shortcut-card" id="editGameSaves" type="button">${t('profileSavesTitle')}</button>` : "";
        const mediaExtras = (canManageSharing || canManageBrowser || savesButton) ? `
            <div class="edit-modal-field" style="margin-top: 8px;">
                <label class="edit-modal-label">${typeof t === 'function' ? t('editShortcutsLabel', 'Atalhos do Sistema') : 'Atalhos do Sistema'}</label>
                <div class="edit-shortcuts-grid">
                    ${savesButton}${sharingBtnHtml}
                    ${extensionsBtnHtml}
                </div>
            </div>
        ` : '';

        const trailerHtml = !isStoreCard && !isMediaCard ? `
            <div class="edit-modal-field edit-trailer-field">
                <label class="edit-modal-label">TRAILER</label>
                <div class="edit-trailer-summary" id="editTrailerSummary">
                    <span class="edit-trailer-icon" aria-hidden="true">
                        <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.5"><rect x="3" y="5" width="18" height="14" rx="2.5"/><path d="m10 9 5 3-5 3V9Z" fill="currentColor" stroke="none"/></svg>
                    </span>
                    <span><strong id="editTrailerStatus"></strong><small id="editTrailerHint"></small></span>
                </div>
                <div class="edit-trailer-url-row" id="editTrailerUrlRow" hidden>
                    <input class="edit-modal-input" id="editTrailerUrlInput" type="url" autocomplete="off" spellcheck="false" placeholder="https://youtube.com/watch?v=..." tabindex="0" />
                </div>
                <div class="edit-artwork-actions edit-trailer-actions">
                    <button class="edit-artwork-btn is-primary" id="editTrailerSearchBtn" type="button" tabindex="0" data-nav-down="#editTrailerLocalBtn">Selecionar trailer</button>
                    <button class="edit-artwork-btn" id="editTrailerLocalBtn" type="button" tabindex="0" data-nav-up="#editTrailerSearchBtn" data-nav-right="#editTrailerUrlBtn" data-nav-down="#editCancelBtn">Vídeo local</button>
                    <button class="edit-artwork-btn" id="editTrailerUrlBtn" type="button" tabindex="0" data-nav-up="#editTrailerSearchBtn" data-nav-left="#editTrailerLocalBtn" data-nav-right="#editTrailerRemoveBtn" data-nav-down="#editCancelBtn">Usar URL</button>
                    <button class="edit-artwork-btn is-danger" id="editTrailerRemoveBtn" type="button" tabindex="0" data-nav-up="#editTrailerSearchBtn" data-nav-left="#editTrailerUrlBtn" data-nav-down="#editSaveBtn">Remover</button>
                </div>
                <span class="edit-modal-input-hint">O trailer começa automaticamente após um breve foco. Arquivos locais funcionam offline.</span>
            </div>` : '';

        const overlay = document.createElement('div');
        overlay.className = 'edit-modal-overlay';
        _editOverlay = overlay;

        overlay.innerHTML = `
            <div class="edit-modal" role="dialog" aria-modal="true" aria-label="${modalTitle}">
                <div class="edit-modal-header">
                    ${contextArt ? `<div class="edit-modal-context-art" aria-hidden="true"><img src="${escapeHtml(contextArt)}" /></div>` : ''}
                    <div>
                        <h3 class="edit-modal-title">${modalTitle}</h3>
                        <p class="edit-modal-subtitle">${modalSubtitle}</p>
                    </div>
                </div>
                <div class="edit-modal-body">
                    <div class="edit-modal-field">
                        <label class="edit-modal-label" for="editNameInput">
                            ${typeof t === 'function' ? t('editModalFieldName', 'NOME NA BIBLIOTECA') : 'NOME NA BIBLIOTECA'}
                        </label>
                        <input class="edit-modal-input" id="editNameInput" type="text" autocomplete="off" spellcheck="false" />
                        <span class="edit-modal-input-hint">
                            ${typeof t === 'function' ? t('editModalHint', 'Pressione enter para alterar') : 'Pressione enter para alterar'}
                        </span>
                    </div>
                    ${canEditLaunchTarget ? `
                    <div class="edit-modal-field">
                        <label class="edit-modal-label" for="editLaunchCommandInput">
                            ${canEditWebUrl
                                ? (typeof t === 'function' ? t('editWebAppUrlLabel', 'URL DO SITE') : 'URL DO SITE')
                                : (typeof t === 'function' ? t('editLaunchCommandLabel', 'CAMINHO') : 'CAMINHO')}
                        </label>
                        <div class="edit-command-row">
                            <input class="edit-modal-input" id="editLaunchCommandInput" type="text" autocomplete="off" spellcheck="false" tabindex="0" ${canEditWebUrl ? '' : 'data-nav-right="#editBrowseLaunchCommandBtn"'} />
                            ${canEditWebUrl ? '' : `
                            <button class="modal-btn secondary edit-command-browse" id="editBrowseLaunchCommandBtn" type="button" tabindex="0" data-nav-left="#editLaunchCommandInput">
                                ${typeof t === 'function' ? t('editLaunchCommandBrowse', 'Alterar') : 'Alterar'}
                            </button>`}
                        </div>
                    </div>` : ''}
                    ${canConfigureMediaHistory ? `
                    <div class="edit-modal-field">
                        <label class="edit-modal-label">${typeof t === 'function' ? t('mediaHistoryCategoryLabel', 'CATEGORIA') : 'CATEGORIA'}</label>
                        <div class="edit-category-options" role="radiogroup" aria-label="${typeof t === 'function' ? t('mediaHistoryCategoryLabel', 'Categoria') : 'Categoria'}">
                            <button class="edit-category-option ${pendingMediaHistoryCategory === 'auto' ? 'active' : ''}" id="editCategoryAutoBtn" type="button" role="radio" aria-checked="${pendingMediaHistoryCategory === 'auto'}" data-media-history-category="auto" data-nav-right="#editCategoryMusicBtn" data-nav-down="#editCategoryVideoLiveBtn" tabindex="0">
                                <strong>${typeof t === 'function' ? t('mediaHistoryCategoryAuto', 'Automático') : 'Automático'}</strong>
                                <small>${typeof t === 'function' ? t('mediaHistoryCategoryAutoHint', 'Usa os metadados fornecidos pelo site.') : 'Usa os metadados fornecidos pelo site.'}</small>
                            </button>
                            <button class="edit-category-option ${pendingMediaHistoryCategory === 'music' ? 'active' : ''}" id="editCategoryMusicBtn" type="button" role="radio" aria-checked="${pendingMediaHistoryCategory === 'music'}" data-media-history-category="music" data-nav-left="#editCategoryAutoBtn" data-nav-down="#editCategoryFilmSeriesBtn" tabindex="0">
                                <strong>${typeof t === 'function' ? t('mediaHistoryCategoryMusic', 'Música') : 'Música'}</strong>
                                <small>${typeof t === 'function' ? t('mediaHistoryCategoryMusicHint', 'Faixas, artistas e álbuns.') : 'Faixas, artistas e álbuns.'}</small>
                            </button>
                            <button class="edit-category-option ${pendingMediaHistoryCategory === 'video-live' ? 'active' : ''}" id="editCategoryVideoLiveBtn" type="button" role="radio" aria-checked="${pendingMediaHistoryCategory === 'video-live'}" data-media-history-category="video-live" data-nav-up="#editCategoryAutoBtn" data-nav-right="#editCategoryFilmSeriesBtn" data-nav-down="#editCategoryDisabledBtn" tabindex="0">
                                <strong>${typeof t === 'function' ? t('mediaHistoryCategoryVideoLive', 'Vídeos / Live') : 'Vídeos / Live'}</strong>
                                <small>${typeof t === 'function' ? t('mediaHistoryCategoryVideoLiveHint', 'Canais, criadores e transmissões.') : 'Canais, criadores e transmissões.'}</small>
                            </button>
                            <button class="edit-category-option ${pendingMediaHistoryCategory === 'film-series' ? 'active' : ''}" id="editCategoryFilmSeriesBtn" type="button" role="radio" aria-checked="${pendingMediaHistoryCategory === 'film-series'}" data-media-history-category="film-series" data-nav-up="#editCategoryMusicBtn" data-nav-left="#editCategoryVideoLiveBtn" data-nav-down="#editCategoryDisabledBtn" tabindex="0">
                                <strong>${typeof t === 'function' ? t('mediaHistoryCategoryFilmSeries', 'Filmes e séries') : 'Filmes e séries'}</strong>
                                <small>${typeof t === 'function' ? t('mediaHistoryCategoryFilmSeriesHint', 'Filmes, séries e episódios.') : 'Filmes, séries e episódios.'}</small>
                            </button>
                            <button class="edit-category-option ${pendingMediaHistoryCategory === 'disabled' ? 'active' : ''}" id="editCategoryDisabledBtn" type="button" role="radio" aria-checked="${pendingMediaHistoryCategory === 'disabled'}" data-media-history-category="disabled" data-nav-up="#editCategoryFilmSeriesBtn" data-nav-down="#editArtworkLocalBtn" tabindex="0">
                                <strong>${typeof t === 'function' ? t('mediaHistoryCategoryDisabled', 'Desativar histórico') : 'Desativar histórico'}</strong>
                                <small>${typeof t === 'function' ? t('mediaHistoryCategoryDisabledHint', 'Não registra novas atividades deste app.') : 'Não registra novas atividades deste app.'}</small>
                            </button>
                        </div>
                    </div>` : ''}
                    <div class="edit-modal-field">
                        <label class="edit-modal-label">${t('artworkWizardTitle')}</label>
                        <div class="edit-artwork-actions">
                            <button class="edit-artwork-btn" id="editArtworkSteamGridBtn" type="button" data-nav-up="${canConfigureMediaHistory ? '#editCategoryDisabledBtn' : ''}" tabindex="0">${t('artworkInternet')}</button>
                            <button class="edit-artwork-btn" id="editArtworkLocalBtn" type="button" data-nav-up="${canConfigureMediaHistory ? '#editCategoryDisabledBtn' : ''}" tabindex="0">${t('artworkChooseComputer')}</button>
                        </div>
                    </div>
                    ${trailerHtml}
                    ${mediaExtras}
                    ${isStoreCard ? `
                    <div class="edit-modal-field" style="margin-top: 8px;">
                        <label class="edit-modal-label">${typeof t === 'function' ? t('storeAutoAddTitle', 'BIBLIOTECA') : 'BIBLIOTECA'}</label>
                        <label class="edit-toggle-row" tabindex="0">
                            <span class="edit-toggle-switch">
                                <input type="checkbox" id="editStoreAutoAdd" tabindex="-1" ${storeAutoAdd ? 'checked' : ''} />
                                <span class="edit-toggle-slider"></span>
                            </span>
                            <span class="edit-toggle-label">${typeof t === 'function' ? t('editStoreAutoAddLabel', 'Adicionar jogos automaticamente') : 'Adicionar jogos automaticamente'}</span>
                        </label>
                        <span class="edit-modal-input-hint">${typeof t === 'function' ? t('editStoreAutoAddHint', 'Jogos novos instalados por esta loja entram na biblioteca ao fechar a loja.') : 'Jogos novos instalados por esta loja entram na biblioteca ao fechar a loja.'}</span>
                    </div>` : ''}
                </div>
                <div class="edit-modal-actions">
                    <button class="modal-btn cancel" id="editCancelBtn" data-nav-up="#editTrailerLocalBtn" data-nav-right="#editSaveBtn">${typeof t === 'function' ? t('editModalCancel', 'Cancelar') : 'Cancelar'}</button>
                    <button class="modal-btn primary" id="editSaveBtn" hidden data-nav-up="#editTrailerRemoveBtn" data-nav-left="#editCancelBtn">${typeof t === 'function' ? t('editModalSave', 'Salvar') : 'Salvar'}</button>
                </div>  
            </div>
        `;
        document.body.appendChild(overlay);

        const input = overlay.querySelector('#editNameInput');
        input.value = currentName;
        const commandInput = overlay.querySelector('#editLaunchCommandInput');
        if (commandInput) commandInput.value = currentLaunchTarget;
        const gridButton = overlay.querySelector('#editArtworkSteamGridBtn');
        const localButton = overlay.querySelector('#editArtworkLocalBtn');
        const lastField = canConfigureMediaHistory ? overlay.querySelector('#editCategoryDisabledBtn') : commandInput || input;
        if (commandInput) input.dataset.navDown = '#editLaunchCommandInput';
        lastField.dataset.navDown = '#editArtworkSteamGridBtn';
        gridButton.dataset.navUp = '#' + lastField.id;
        gridButton.dataset.navRight = '#editArtworkLocalBtn';
        localButton.dataset.navLeft = '#editArtworkSteamGridBtn';
        gridButton.dataset.navDown = '#editArtworkLocalBtn';
        localButton.dataset.navUp = '#editArtworkSteamGridBtn';
        const trailerButton = overlay.querySelector('#editTrailerSearchBtn');
        if (trailerButton) {
            localButton.dataset.navDown = '#editTrailerSearchBtn';
            trailerButton.dataset.navUp = '#editArtworkLocalBtn';
        }
        if (isStoreCard) {
            input.disabled = true;
            input.setAttribute('aria-readonly', 'true');
            const hint = overlay.querySelector('.edit-modal-input-hint');
            if (hint) hint.textContent = typeof t === 'function' ? t('editStoreNameLocked', 'O nome da loja é fixo.') : 'O nome da loja é fixo.';
        }

        const normalizedUrl = value => value && !/^https?:\/\//i.test(value) ? `https://${value}` : value;
        const hasPendingChanges = () => {
            const name = input.value.trim();
            const target = commandInput?.value?.trim() || '';
            const trailer = pendingTrailerType === 'url' ? normalizedUrl(pendingTrailerSource) : pendingTrailerSource;
            return (!isStoreCard && !!name && name !== currentName) ||
                (canEditLaunchTarget && !!target && (canEditWebUrl ? normalizedUrl(target) : target) !== currentLaunchTarget) ||
                (!isStoreCard && !isMediaCard && (trailer !== currentTrailerSource || pendingTrailerType !== currentTrailerType)) ||
                (canConfigureMediaHistory && pendingMediaHistoryCategory !== currentMediaHistoryCategory) ||
                (isStoreCard && overlay.querySelector('#editStoreAutoAdd')?.checked !== storeAutoAdd);
        };
        const refreshSaveState = () => {
            const dirty = hasPendingChanges(), save = overlay.querySelector('#editSaveBtn');
            if (!dirty && document.activeElement === save) overlay.querySelector('#editCancelBtn')?.focus();
            save.hidden = !dirty;
            const wasDirty = save.dataset.pendingChanges === 'true';
            save.dataset.pendingChanges = String(dirty);
            if (dirty) {
                save.dataset.gamepadHint = 'start';
                if (!wasDirty && typeof updateGamepadUI === 'function' && typeof isGamepadConnected !== 'undefined' && isGamepadConnected) {
                    updateGamepadUI(true, typeof _controllerType !== 'undefined' ? _controllerType : 'generic');
                }
            } else {
                delete save.dataset.gamepadHint;
                save.querySelector('.gp-hint')?.remove();
            }
            overlay.querySelector('#editCancelBtn').textContent = dirty ? t('editModalCancel', 'Cancelar') : t('navBack', 'Voltar');
        };
        overlay.addEventListener('input', refreshSaveState);
        overlay.addEventListener('change', refreshSaveState);

        const doClose = () => {
            if (_editOverlay !== overlay) return;
            isEditModalOpen = false;
            window._editModalSave = null;
            window._editModalClose = null;
            window._editLaunchCommandBrowseResult = null;
            window._editTrailerBrowseResult = null;
            window._editTrailerBrowserUrlResult = null;
            window._vkbForceClose();
            overlay.style.opacity = '0';
            overlay.style.transition = 'opacity 0.12s';
            setTimeout(() => { overlay.remove(); if (_editOverlay === overlay) _editOverlay = null; }, 130);
            window.focusFeaturedCard?.();
        };

        overlay.querySelector('#editExtensionsBtn')?.addEventListener('click', () => {
            doClose();
            window.openExtensionsManager?.();
        });

        overlay.querySelector('#editGameSaves')?.addEventListener('click', () => {
            doClose();
            openProfileSavePanel(card);
        });

        overlay.querySelector('#editSharingBtn')?.addEventListener('click', () => {
            const appId = card.dataset.appId || card.dataset.gameId || '';
            doClose();
            window._navMenuOpenAccountSharing?.(appId);
        });

        const editArtwork = (mode, button) => openArtworkWizard(card, mode, card.dataset.assetQuery || input.value.trim() || currentName, {
            returnFocus: button,
            onCommittedClose: () => {
                if (_editOverlay !== overlay || !ownsSession()) return;
                if (hasPendingChanges()) { refreshSaveState(); return; }
                doClose();
                window._ctxMenuClose?.({ restoreFocus:false });
                if (window.isNavMenuOpen) window.closeNavMenu?.();
                return true;
            }
        });
        overlay.querySelector('#editArtworkSteamGridBtn')?.addEventListener('click', event => editArtwork('steamgrid', event.currentTarget));
        overlay.querySelector('#editArtworkLocalBtn')?.addEventListener('click', event => editArtwork('local', event.currentTarget));

        const trailerStatus = overlay.querySelector('#editTrailerStatus');
        const trailerHint = overlay.querySelector('#editTrailerHint');
        const trailerUrlRow = overlay.querySelector('#editTrailerUrlRow');
        const trailerUrlInput = overlay.querySelector('#editTrailerUrlInput');
        const trailerRemoveBtn = overlay.querySelector('#editTrailerRemoveBtn');
        const trailerDisplayName = source => {
            if (!source) return 'Nenhum trailer';
            if (pendingTrailerType === 'local') {
                if (source.startsWith('https://data.local/')) return 'Vídeo local';
                try { return decodeURIComponent(source.split(/[\\/]/).pop() || 'Vídeo local'); }
                catch { return 'Vídeo local'; }
            }
            try { return new URL(source).hostname.replace(/^www\./, ''); }
            catch { return 'Trailer online'; }
        };
        const refreshTrailerSummary = () => {
            refreshSaveState();
            if (!trailerStatus) return;
            trailerStatus.textContent = trailerDisplayName(pendingTrailerSource);
            if (trailerHint) trailerHint.textContent = pendingTrailerSource
                ? (pendingTrailerType === 'local' ? 'Salvo no dispositivo' : 'Requer conexão com a internet')
                : 'Adicione um vídeo local ou uma URL do YouTube';
            if (trailerRemoveBtn) trailerRemoveBtn.disabled = !pendingTrailerSource;
        };

        if (trailerUrlInput && pendingTrailerSource && pendingTrailerType !== 'local') {
            trailerUrlInput.value = pendingTrailerSource;
            trailerUrlRow.hidden = false;
        }

        const refreshMediaHistoryCategory = () => {
            overlay.querySelectorAll('[data-media-history-category]').forEach(button => {
                const active = button.dataset.mediaHistoryCategory === pendingMediaHistoryCategory;
                button.classList.toggle('active', active);
                button.setAttribute('aria-checked', String(active));
            });
        };
        overlay.querySelectorAll('[data-media-history-category]').forEach(button => {
            button.addEventListener('click', () => {
                pendingMediaHistoryCategory = button.dataset.mediaHistoryCategory || 'auto';
                refreshMediaHistoryCategory();
                refreshSaveState();
                button.focus({ preventScroll: true });
            });
        });
        refreshTrailerSummary();

        window._editTrailerBrowseResult = path => {
            if (!path || !document.body.contains(overlay)) return;
            pendingTrailerSource = path;
            pendingTrailerType = 'local';
            if (trailerUrlInput) trailerUrlInput.value = '';
            if (trailerUrlRow) trailerUrlRow.hidden = true;
            refreshTrailerSummary();
            overlay.querySelector('#editTrailerLocalBtn')?.focus({ preventScroll: true });
        };

        window._editTrailerBrowserUrlResult = url => {
            if (!url || !document.body.contains(overlay)) return;
            pendingTrailerSource = url;
            pendingTrailerType = 'url';
            if (trailerUrlInput) trailerUrlInput.value = url;
            if (trailerUrlRow) trailerUrlRow.hidden = false;
            refreshTrailerSummary();
            setTimeout(() => overlay.querySelector('#editTrailerSearchBtn')?.focus({ preventScroll: true }), 180);
        };

        overlay.querySelector('#editTrailerLocalBtn')?.addEventListener('click', () => {
            postToHost({
                action: 'browseGameTrailer',
                dialogTitle: 'Selecionar trailer',
                initialPath: pendingTrailerType === 'local' && !pendingTrailerSource.startsWith('https://data.local/')
                    ? pendingTrailerSource
                    : ''
            });
        });

        overlay.querySelector('#editTrailerUrlBtn')?.addEventListener('click', () => {
            if (!trailerUrlRow || !trailerUrlInput) return;
            trailerUrlRow.hidden = false;
            if (pendingTrailerType !== 'local') trailerUrlInput.value = pendingTrailerSource;
            requestAnimationFrame(() => trailerUrlInput.focus({ preventScroll: true }));
        });

        trailerUrlInput?.addEventListener('input', () => {
            pendingTrailerSource = trailerUrlInput.value.trim();
            pendingTrailerType = pendingTrailerSource ? 'url' : '';
            refreshTrailerSummary();
        });

        overlay.querySelector('#editTrailerSearchBtn')?.addEventListener('click', () => {
            const query = encodeURIComponent(`${input.value.trim() || currentName} trailer oficial`);
            postToHost({ action: 'openTrailerBrowserCapture', url: `https://www.youtube.com/results?search_query=${query}` });
        });

        trailerRemoveBtn?.addEventListener('click', () => {
            pendingTrailerSource = '';
            pendingTrailerType = '';
            if (trailerUrlInput) trailerUrlInput.value = '';
            if (trailerUrlRow) trailerUrlRow.hidden = true;
            refreshTrailerSummary();
        });

        window._editLaunchCommandBrowseResult = (path) => {
            if (!path || !commandInput || !document.body.contains(overlay)) return;
            commandInput.value = path;
            commandInput.dispatchEvent(new Event('input', { bubbles: true }));
            commandInput.focus({ preventScroll: true });
        };

        overlay.querySelector('#editBrowseLaunchCommandBtn')?.addEventListener('click', () => {
            postToHost({
                action: 'browseEditLaunchCommand',
                dialogTitle: typeof t === 'function' ? t('editLaunchCommandDialogTitle', 'Selecionar programa ou atalho') : 'Selecionar programa ou atalho',
                initialPath: commandInput?.value?.trim() || currentLaunchTarget
            });
        });

        const doSave = () => {
            if (_editOverlay !== overlay || !isEditModalOpen || !ownsSession() || !hasPendingChanges()) return;
            const newName = input.value.trim();
            const nameChanged = newName && newName !== currentName;
            let newLaunchTarget = commandInput?.value?.trim() || '';
            if (canEditWebUrl && newLaunchTarget && !/^https?:\/\//i.test(newLaunchTarget))
                newLaunchTarget = `https://${newLaunchTarget}`;

            if (canEditWebUrl) {
                let validWebUrl = false;
                try {
                    const parsedUrl = new URL(newLaunchTarget);
                    validWebUrl = ['http:', 'https:'].includes(parsedUrl.protocol) && !!parsedUrl.hostname;
                } catch { }
                if (!validWebUrl) {
                    commandInput?.classList.add('error');
                    commandInput?.focus({ preventScroll: true });
                    return;
                }
            }

            const launchCommandChanged = canEditLaunchCommand && !!newLaunchTarget && newLaunchTarget !== currentLaunchTarget;
            const webUrlChanged = canEditWebUrl && newLaunchTarget !== currentLaunchTarget;
            if (pendingTrailerType === 'url' && pendingTrailerSource && !/^https?:\/\//i.test(pendingTrailerSource))
                pendingTrailerSource = `https://${pendingTrailerSource}`;
            if (pendingTrailerType === 'url' && pendingTrailerSource) {
                try {
                    const trailerUrl = new URL(pendingTrailerSource);
                    if (!['http:', 'https:'].includes(trailerUrl.protocol) || !trailerUrl.hostname) throw new Error('invalid');
                } catch {
                    trailerUrlInput?.classList.add('error');
                    trailerUrlInput?.focus({ preventScroll: true });
                    return;
                }
            }
            const trailerChanged = !isStoreCard && !isMediaCard &&
                (pendingTrailerSource !== currentTrailerSource || pendingTrailerType !== currentTrailerType);
            const mediaHistoryCategoryChanged = canConfigureMediaHistory &&
                pendingMediaHistoryCategory !== currentMediaHistoryCategory;

            const storeAutoAddCheckbox = overlay.querySelector('#editStoreAutoAdd');
            const newStoreAutoAdd = storeAutoAddCheckbox ? storeAutoAddCheckbox.checked : storeAutoAdd;
            const storeAutoAddChanged = isStoreCard && newStoreAutoAdd !== storeAutoAdd;
            const editEntityId = isMediaCard
                ? (card.dataset.appId || card.dataset.gameId || card.dataset.appUrl)
                : card.dataset.gameId;
            if (nameChanged) {
                const gameId = editEntityId;
                const allCards = Array.from(document.querySelectorAll('.card, .nav-vertical-card')).filter(c =>
                    c.dataset.gameId === gameId || c.dataset.appId === gameId
                );

                // Gera as novas artes com o nome atualizado
                const iconBase64 = card.dataset.iconBase64 || '';
                const newLogoSvg = window.generateFallbackSvg(newName, 'logo', iconBase64);
                const newGridSvg = window.generateFallbackSvg(newName, 'grid', iconBase64);
                const newHorizSvg = window.generateFallbackSvg(newName, 'horizontal', iconBase64);

                allCards.forEach(c => {
                    // Atualiza o texto normal da UI
                    const titleEl = c.querySelector('.title, .nav-vertical-card-title');
                    if (titleEl) titleEl.innerText = newName;

                    // 1. Atualiza a LOGO
                    if (c.dataset.logo && c.dataset.logo.startsWith('data:image/svg+xml')) {
                        c.dataset.logo = newLogoSvg;
                        if (c.dataset.staticLogo) c.dataset.staticLogo = newLogoSvg;

                        if (c.classList.contains('featured')) {
                            const gameLogoEl = document.getElementById('gameLogo');
                            if (gameLogoEl) gameLogoEl.src = newLogoSvg;
                        }
                    }

                    // 2. Atualiza a Capa Vertical (Grid em pé)
                    if (c.dataset.vertical && c.dataset.vertical.startsWith('data:image/svg+xml')) {
                        c.dataset.vertical = newGridSvg;
                        if (c.dataset.staticVertical) c.dataset.staticVertical = newGridSvg;

                        if (!c.classList.contains('featured')) {
                            const img = c.querySelector('img');
                            if (img) img.src = newGridSvg;
                        }
                    }

                    // 3. Atualiza a Capa Horizontal (Grid deitado, do Featured)
                    if (c.dataset.horizontal && c.dataset.horizontal.startsWith('data:image/svg+xml')) {
                        c.dataset.horizontal = newHorizSvg;
                        if (c.dataset.staticHorizontal) c.dataset.staticHorizontal = newHorizSvg;

                        // Se estiver em destaque, a imagem visível no src do <img> é a horizontal
                        if (c.classList.contains('featured')) {
                            const img = c.querySelector('img');
                            if (img) img.src = newHorizSvg;
                        }
                    }
                });

                if (typeof _menuData !== 'undefined') {
                    ['games', 'media'].forEach(cat => {
                        if (!_menuData[cat]) return;
                        const item = _menuData[cat].find(i => (i.LaunchUrl || i.Path || i.Url || i.Id) === gameId);
                        if (item) item.Name = newName;
                    });
                }
            }

            if (isStoreCard) {
                const storeId = card.dataset.appId || card.dataset.id || card.dataset.appUrl || '';
                if (storeAutoAddChanged && storeId) {
                    window._storeAutoAddSettings = window._storeAutoAddSettings || {};
                    window._storeAutoAddSettings[storeId] = newStoreAutoAdd;
                    postToHost({ action: 'setStoreAutoAdd', store: storeId, enabled: newStoreAutoAdd });
                }
            } else if (nameChanged || launchCommandChanged || webUrlChanged || trailerChanged || mediaHistoryCategoryChanged) {
                const gameId = editEntityId;
                const payload = { action: 'editGame', gameId };
                if (nameChanged) payload.newName = newName;
                if (launchCommandChanged) payload.newLaunchCommand = newLaunchTarget;
                if (webUrlChanged) payload.newUrl = newLaunchTarget;
                if (mediaHistoryCategoryChanged) payload.mediaHistoryCategory = pendingMediaHistoryCategory;
                if (trailerChanged) {
                    payload.newTrailerSource = pendingTrailerSource;
                    payload.newTrailerType = pendingTrailerType;
                }
                postToHost(payload);

                if (mediaHistoryCategoryChanged) {
                    document.querySelectorAll('.card, .nav-vertical-card').forEach(candidate => {
                        if (candidate.dataset.appId === gameId)
                            candidate.dataset.mediaHistoryCategory = pendingMediaHistoryCategory;
                    });
                    window.AppStore?.mutations?.patchItem?.('media', gameId, {
                        mediaHistoryCategory: pendingMediaHistoryCategory
                    });
                }

                if (launchCommandChanged) {
                    document.querySelectorAll('.card, .nav-vertical-card').forEach(candidate => {
                        if (candidate.dataset.gameId === gameId || candidate.dataset.appId === gameId)
                            candidate.dataset.launchCommand = newLaunchTarget;
                    });
                    window.AppStore?.mutations?.patchItem?.(libraryChannel, gameId, { launchCommand: newLaunchTarget });
                    if (typeof _menuData !== 'undefined' && Array.isArray(_menuData[libraryChannel])) {
                        const menuItem = _menuData[libraryChannel].find(item =>
                            (item.LaunchUrl || item.Path || item.Url || item.Id) === gameId);
                        if (menuItem) menuItem.LaunchCommand = newLaunchTarget;
                    }
                }

                if (webUrlChanged) {
                    document.querySelectorAll('.card, .nav-vertical-card').forEach(candidate => {
                        if (candidate.dataset.appId !== gameId) return;
                        candidate.dataset.appUrl = newLaunchTarget;
                        if (candidate.classList.contains('nav-vertical-card')) candidate.dataset.gameId = newLaunchTarget;
                    });
                    window.AppStore?.mutations?.patchItem?.('media', gameId, { url: newLaunchTarget });
                    if (typeof _menuData !== 'undefined' && Array.isArray(_menuData.media)) {
                        const menuItem = _menuData.media.find(item => (item.Id || item.Url) === gameId);
                        if (menuItem) menuItem.Url = newLaunchTarget;
                    }
                    window._navMenuDataChanged?.('media');
                }

            }

            doClose();
        };

        overlay.querySelector('#editSaveBtn').addEventListener('click', doSave);
        overlay.querySelector('#editCancelBtn').addEventListener('click', doClose);
        overlay.addEventListener('mousedown', e => { if (e.target === overlay) doClose(); });

        // ── GESTÃO CENTRAL DE TECLADO E CONTROLE (Foco Perfeito) ──
        overlay.addEventListener('keydown', e => {
            if (window._vkbIsOpen) return;

            // 1. Enter no Input -> Abre o teclado virtual
            if ((e.target.id === 'editNameInput' || e.target.id === 'editLaunchCommandInput' || e.target.id === 'editTrailerUrlInput') && e.key === 'Enter') {
                e.preventDefault();
                window._vkbOpen?.(e.target);
                return;
            }

            // 2. Enter no Checkbox -> Marca/Desmarca
            if (e.target.classList.contains('edit-toggle-row') && (e.key === 'Enter' || e.key === ' ')) {
                e.preventDefault();
                const chk = e.target.querySelector('input[type="checkbox"]');
                if (chk) chk.checked = !chk.checked;
                refreshSaveState();
                return;
            }

            // 3. Voltar / Cancelar (Botão B no controle ou Esc)
            if (e.key === 'Escape') {
                e.preventDefault();
                doClose();
                return;
            }

            // 4. "DESENTUPIDOR DE FOCO": Se o motor do navegador travar nas bordas do modal
            if (['ArrowDown', 'ArrowUp', 'ArrowLeft', 'ArrowRight'].includes(e.key)) {
                const activeBefore = document.activeElement;

                // Espera meio milissegundo pra ver se o navegador moveu sozinho
                setTimeout(() => {
                    const activeAfter = document.activeElement;

                    // Se o foco não andou nada (bateu na barreira invisível)
                    if (activeBefore === activeAfter) {
                        // Mapeia tudo que é clicável no modal
                        const focusables = Array.from(overlay.querySelectorAll('input, button, .edit-toggle-row'))
                            .filter(el => el.offsetParent !== null && !el.disabled);

                        const currentIndex = focusables.indexOf(activeBefore);
                        if (currentIndex === -1) return;

                        // Força a descida
                        if (e.key === 'ArrowDown' && currentIndex < focusables.length - 1) {
                            focusables[currentIndex + 1].focus();
                        }
                        // Força a subida
                        else if (e.key === 'ArrowUp' && currentIndex > 0) {
                            focusables[currentIndex - 1].focus();
                        }
                        // Alterna entre Cancelar <-> Salvar no rodapé
                        else if (e.key === 'ArrowRight' && activeBefore.id === 'editCancelBtn') {
                            overlay.querySelector('#editSaveBtn')?.focus();
                        }
                        else if (e.key === 'ArrowLeft' && activeBefore.id === 'editSaveBtn') {
                            overlay.querySelector('#editCancelBtn')?.focus();
                        }
                    }
                }, 10);
            }
        });

        // Mantém as declarações finais que já existiam
        window._editModalClose = doClose;
        window._editModalSave = doSave;
        isEditModalOpen = true;
        refreshSaveState();

        requestAnimationFrame(() => {
            if (isStoreCard) {
                overlay.querySelector('#editArtworkSteamGridBtn')?.focus({ preventScroll: true });
            } else {
                input.focus();
                input.setSelectionRange(input.value.length, input.value.length);
            }
        });
    } 

    // ══════════════════════════════════════════════════════════════════════════
    // Teclado Virtual
    // ══════════════════════════════════════════════════════════════════════════

    window._vkbIsOpen = false;
    window._doorpiShouldOpenVkbFromEvent = () =>
        window._doorpiIsControllerActivation?.() === true;

    const VKB = (() => {
        const ALPHA_ROWS = [
            ['1', '2', '3', '4', '5', '6', '7', '8', '9', '0', '-', 'BKSP'],
            ['q', 'w', 'e', 'r', 't', 'y', 'u', 'i', 'o', 'p', '´', 'ENTER'],
            ['a', 's', 'd', 'f', 'g', 'h', 'j', 'k', 'l', 'ç', '~', 'CANCEL'],
            ['SHIFT', 'z', 'x', 'c', 'v', 'b', 'n', 'm', ',', '.', '^', '?'],
            ['SYM', 'CURSOR_LEFT', 'SPACE', 'CURSOR_RIGHT', '.com']
        ];
        const SPECIAL_ROWS = [
            ['!', '@', '#', '$', '%', '&', '*', '(', ')', '_', '+', 'BKSP'],
            ['/', '\\', '|', '=', '÷', '×', '{', '}', '[', ']', '`', 'ENTER'],
            [':', ';', '"', "'", '€', '£', '¥', '©', '®', '°', '¨', 'CANCEL'],
            ['SHIFT', '<', '>', '¿', '¡', '~', '´', '^', ',', '.', '?', '-'],
            ['ABC', 'CURSOR_LEFT', 'SPACE', 'CURSOR_RIGHT', '.com']
        ];
        const NUMERIC_ROWS = [
            ['1', '2', '3'],
            ['4', '5', '6'],
            ['7', '8', '9'],
            ['BKSP', '0', 'ENTER'],
            ['CANCEL']
        ];
        const ACCENT_KEYS = new Set(['´', '~', '^', '`', '¨']);
        const CONTROLLER_HINTS = {
            BKSP: 'X',
            ENTER: 'START',
            CANCEL: 'B',
            SHIFT: 'L3',
            SYM: 'LT',
            ABC: 'LT',
            SPACE: 'Y',
            CURSOR_LEFT: 'LB',
            CURSOR_RIGHT: 'RB'
        };
        const KEY_UNITS = {
            BKSP: 2,
            ENTER: 2,
            CANCEL: 2,
            SHIFT: 2,
            SYM: 2,
            ABC: 2,
            SPACE: 7,
            CURSOR_LEFT: 1,
            CURSOR_RIGHT: 1,
            '.com': 2
        };

        let _el = null;
        let _callbacks = {};
        let _returnFocusEl = null;
        let _shifted = false;
        let _inputEl = null;
        let _cursorPos = 0;
        let _mode = 'text';
        let _pendingAccent = null;

        function _rowsForMode() {
            if (_mode === 'numeric') return NUMERIC_ROWS;
            return _mode === 'special' ? SPECIAL_ROWS : ALPHA_ROWS;
        }

        function _labelForKey(key) {
            switch (key) {
                case 'BKSP': return t('vkbBackspace');
                case 'ENTER': return t('vkbEnter');
                case 'CANCEL': return t('vkbClose');
                case 'SHIFT': return t('vkbShift');
                case 'SYM': return t('vkbSym');
                case 'ABC': return t('vkbAbc');
                case 'SPACE': return t('vkbSpace');
                case 'CURSOR_LEFT': return '←';
                case 'CURSOR_RIGHT': return '→';
                default:
                    if (_mode === 'text' && key.length === 1 && /[a-zç]/i.test(key)) {
                        return _shifted ? key.toLocaleUpperCase() : key.toLocaleLowerCase();
                    }
                    return key;
            }
        }

        function _buttonHtml(key, row, col) {
            const label = _labelForKey(key);
            const hint = CONTROLLER_HINTS[key] || '';
            const isAction = !!hint || ['BKSP', 'ENTER', 'CANCEL', 'SHIFT', 'SYM', 'ABC', 'SPACE', 'CURSOR_LEFT', 'CURSOR_RIGHT'].includes(key);
            const classes = ['vkb-key'];
            if (isAction) classes.push('action');
            if (key === 'SPACE') classes.push('space-key');
            if (key === _pendingAccent) classes.push('accent-pending');
            if (key === 'SHIFT' && _shifted) classes.push('shifted');
            return `<button class="${classes.join(' ')}" data-key="${_esc(key)}" data-row="${row}" data-col="${col}" style="--vkb-unit:${KEY_UNITS[key] || 1}" tabindex="0">
                <span class="vkb-key-label">${_esc(label)}</span>
                ${hint ? `<span class="vkb-pad-icon ${hint === 'START' ? 'start' : ''}">${_esc(hint)}</span>` : ''}
            </button>`;
        }

        function _build() {
            if (_el) return;
            _el = document.createElement('div');
            _el.className = 'vkb-overlay';
            _el.innerHTML = `
                <div class="vkb-preview-wrap">
                    <span class="vkb-preview-label">${t('vkbPreviewLabel')}</span>
                    <div class="vkb-preview-text" id="vkbPreview"></div>
                </div>
                <div class="vkb-grid"></div>
            `;
            document.body.appendChild(_el);
        }

        function _wireKeys() {
            _el?.querySelectorAll('.vkb-key').forEach(btn => {
                btn.addEventListener('click', (e) => {
                    e.preventDefault();
                    e.stopPropagation();
                    _pressKey(btn.dataset.key);
                });
            });
        }

        function _renderKeys(mode, preferredFocusKey = '') {
            if (!_el) return;
            _mode = mode === 'numeric' ? 'numeric' : mode === 'special' ? 'special' : 'text';
            _el.classList.toggle('numeric', _mode === 'numeric');
            _el.classList.toggle('special', _mode === 'special');
            const grid = _el.querySelector('.vkb-grid');
            if (!grid) return;

            const rows = _rowsForMode();
            grid.innerHTML = rows.map((row, r) =>
                `<div class="vkb-row">${row.map((key, c) => _buttonHtml(key, r, c)).join('')}</div>`
            ).join('');
            _wireKeys();
            _setShiftVisual(_shifted, false);
            _syncAccentVisual();

            const focusKey = preferredFocusKey || (_mode === 'numeric' ? '1' : rows[0][0]);
            requestAnimationFrame(() => {
                _el?.querySelector(`[data-key="${CSS.escape(focusKey)}"]`)?.focus();
                _positionOverlay();
            });
        }

        function _syncCursorToInput() {
            if (!_inputEl) return;
            try { _inputEl.setSelectionRange(_cursorPos, _cursorPos); } catch (_) { }
        }

        function _dispatchInputChange() {
            if (!_inputEl) return;
            _inputEl.dispatchEvent(new Event('input', { bubbles: true }));
            _inputEl.dispatchEvent(new Event('change', { bubbles: true }));
        }

        function _insertText(text) {
            if (!_inputEl || text == null) return;
            const val = _inputEl.value || '';
            const maxLen = Number.parseInt(_inputEl.getAttribute('maxlength') || '', 10);
            if (Number.isFinite(maxLen) && maxLen > 0 && val.length + text.length > maxLen) return;
            _inputEl.value = val.substring(0, _cursorPos) + text + val.substring(_cursorPos);
            _cursorPos += text.length;
            _syncCursorToInput();
            _dispatchInputChange();
        }

        function _deleteText() {
            if (!_inputEl) return;
            if (_pendingAccent) {
                _pendingAccent = null;
                _syncAccentVisual();
                _renderPreview();
                return;
            }
            if (_cursorPos <= 0) return;
            const val = _inputEl.value || '';
            _inputEl.value = val.substring(0, _cursorPos - 1) + val.substring(_cursorPos);
            _cursorPos--;
            _syncCursorToInput();
            _dispatchInputChange();
        }

        function _getAccentedCharacter(accent, letter) {
            if (!letter || letter.length !== 1) return null;
            const upper = letter === letter.toLocaleUpperCase() && letter !== letter.toLocaleLowerCase();
            const base = letter.toLocaleLowerCase();
            const map = {
                '´': { a: 'á', e: 'é', i: 'í', o: 'ó', u: 'ú', c: 'ç' },
                '~': { a: 'ã', o: 'õ', n: 'ñ' },
                '^': { a: 'â', e: 'ê', i: 'î', o: 'ô', u: 'û' },
                '`': { a: 'à', e: 'è', i: 'ì', o: 'ò', u: 'ù' },
                '¨': { a: 'ä', e: 'ë', i: 'ï', o: 'ö', u: 'ü', y: 'ÿ' }
            };
            const result = map[accent]?.[base];
            return result ? (upper ? result.toLocaleUpperCase() : result) : null;
        }

        function _flushPendingAccent() {
            if (!_pendingAccent) return;
            const accent = _pendingAccent;
            _pendingAccent = null;
            _insertText(accent);
            _syncAccentVisual();
        }

        function _syncAccentVisual() {
            _el?.querySelectorAll('.vkb-key').forEach(btn => {
                btn.classList.toggle('accent-pending', !!_pendingAccent && btn.dataset.key === _pendingAccent);
            });
        }

        function _inputCharacter(raw) {
            if (!_inputEl || raw == null) return;
            let value = raw;
            if (_mode === 'numeric' && !/^\d$/.test(value)) return;
            if (_mode === 'text' && value.length === 1 && /[a-zç]/i.test(value)) {
                value = _shifted ? value.toLocaleUpperCase() : value.toLocaleLowerCase();
            }

            if (_pendingAccent) {
                const composed = value.length === 1 ? _getAccentedCharacter(_pendingAccent, value) : null;
                if (composed) _insertText(composed);
                else {
                    const accent = _pendingAccent;
                    _pendingAccent = null;
                    _insertText(accent);
                    _insertText(value);
                }
                _pendingAccent = null;
                _syncAccentVisual();
            } else {
                _insertText(value);
            }
        }

        function _pressKey(key) {
            if (!_inputEl || !key) return;
            if (_mode === 'numeric' && !/^\d$/.test(key) && !['BKSP', 'ENTER', 'CANCEL'].includes(key)) return;

            if (ACCENT_KEYS.has(key)) {
                if (_pendingAccent === key) {
                    _insertText(key);
                    _pendingAccent = null;
                } else {
                    _pendingAccent = key;
                }
                _syncAccentVisual();
                _renderPreview();
                return;
            }

            if (key === 'BKSP') _deleteText();
            else if (key === 'SHIFT') { _setShiftVisual(!_shifted); return; }
            else if (key === 'SYM') { _renderKeys('special', '!'); _renderPreview(); return; }
            else if (key === 'ABC') { _renderKeys('text', 'q'); _renderPreview(); return; }
            else if (key === 'CURSOR_LEFT') { _flushPendingAccent(); _moveCursor(-1); return; }
            else if (key === 'CURSOR_RIGHT') { _flushPendingAccent(); _moveCursor(1); return; }
            else if (key === 'SPACE') {
                if (_pendingAccent) _flushPendingAccent();
                else _insertText(' ');
            }
            else if (key === 'ENTER') { _submitEnter(); return; }
            else if (key === 'CANCEL') { _pendingAccent = null; _cancelWithCallback(); return; }
            else _inputCharacter(key);

            _renderPreview();
        }

        function _renderPreview() {
            const el = document.getElementById('vkbPreview');
            if (!el || !_inputEl) return;
            const val = _inputEl.value || '';
            const previewVal = _inputEl.type === 'password' ? '*'.repeat(val.length) : val;
            const formatHtml = (text) => _esc(text).replace(/ /g, '&nbsp;');
            const left = previewVal.substring(0, _cursorPos);
            const right = previewVal.substring(_cursorPos);
            const accent = _pendingAccent ? `<span class="vkb-pending-accent">${_esc(_pendingAccent)}</span>` : '';
            el.innerHTML = `${formatHtml(left)}<span class="vkb-cursor"></span>${formatHtml(right)}${accent}`;
        }

        function _moveCursor(dir) {
            if (!_inputEl) return;
            _flushPendingAccent();
            const newPos = _cursorPos + dir;
            if (newPos >= 0 && newPos <= (_inputEl.value || '').length) _cursorPos = newPos;
            _syncCursorToInput();
            _renderPreview();
        }

        function _setShiftVisual(on, rerender = true) {
            _shifted = !!on;
            _el?.querySelector('[data-key="SHIFT"]')?.classList.toggle('shifted', _shifted);
            _el?.querySelectorAll('.vkb-key').forEach(k => {
                const key = k.dataset.key;
                const label = k.querySelector('.vkb-key-label');
                if (label && key && _mode === 'text' && key.length === 1 && /[a-zç]/i.test(key)) {
                    label.textContent = _shifted ? key.toLocaleUpperCase() : key.toLocaleLowerCase();
                }
            });
            if (rerender) _renderPreview();
        }

        function _positionOverlay() {
            if (!_el || !_inputEl || _el.style.display === 'none') return;
            const anchor = _callbacks.anchorElement?.isConnected ? _callbacks.anchorElement : _inputEl;
            const rect = anchor.getBoundingClientRect();
            const margin = 14;
            const numeric = _mode === 'numeric';
            const width = numeric
                ? Math.min(360, Math.max(280, window.innerWidth - 32))
                : Math.min(window.innerWidth - 32, Math.max(620, Math.min(1080, window.innerWidth * 0.72)));
            _el.style.width = `${Math.round(width)}px`;
            const measured = _el.getBoundingClientRect();
            const height = measured.height || 300;
            const offsetX = Number(_callbacks.offsetX) || 0;
            const desiredCenter = _callbacks.align === 'start'
                ? rect.left + width / 2
                : _callbacks.align === 'end'
                    ? rect.right - width / 2
                    : rect.left + rect.width / 2;
            const center = Math.max(16 + width / 2, Math.min(window.innerWidth - 16 - width / 2, desiredCenter + offsetX));
            const above = rect.top - height - margin;
            const below = rect.bottom + margin + (Number(_callbacks.offsetY) || 0);
            const forceBelow = _callbacks.placement === 'below';
            const forceTop = _callbacks.placement === 'top';
            const top = forceTop
                ? 12
                : forceBelow
                    ? Math.min(Math.max(12, below), Math.max(12, window.innerHeight - height - 12))
                    : (above >= 12 ? above : Math.min(Math.max(12, below), Math.max(12, window.innerHeight - height - 12)));
            _el.style.left = `${Math.round(center)}px`;
            _el.style.top = `${Math.round(top)}px`;
        }

        function _open(targetInput, callbacks = {}) {
            if (_inputEl && _inputEl !== targetInput) _inputEl.classList.remove('vkb-active');
            _callbacks = callbacks || {};
            _returnFocusEl = targetInput?._doorpiVkbReturnFocus || targetInput || document.activeElement;
            _inputEl = targetInput || document.getElementById('editNameInput');
            if (!_inputEl) return;

            _pendingAccent = null;
            _build();
            _renderKeys(_callbacks.mode || (window._vkbIsNumericInput?.(_inputEl) ? 'numeric' : 'text'));
            _el.querySelector('.vkb-preview-label').textContent = t('vkbPreviewLabel');

            _cursorPos = _inputEl.selectionStart ?? (_inputEl.value || '').length;
            _cursorPos = Math.max(0, Math.min((_inputEl.value || '').length, _cursorPos));
            _inputEl.classList.add('vkb-active');
            if (typeof _editOverlay !== 'undefined' && _editOverlay) _editOverlay.classList.add('vkb-active');

            _el.style.display = 'block';
            _renderPreview();
            _syncCursorToInput();
            _positionOverlay();

            requestAnimationFrame(() => {
                _positionOverlay();
                _el.classList.add('visible');
                window._vkbIsOpen = true;
                _el.querySelector(`[data-key="${_mode === 'numeric' ? '1' : 'q'}"]`)?.focus();
            });
        }

        function _forceClose(options = {}) {
            if (!_el) return;
            const immediate = options?.immediate === true;
            const restoreFocus = options?.restoreFocus !== false && document.visibilityState !== 'hidden';
            const closedInput = _inputEl;
            _callbacks = {};
            _pendingAccent = null;
            window._vkbIsOpen = false;
            _el.classList.remove('visible');
            if (immediate) _el.style.display = 'none';

            if (_inputEl) { _inputEl.classList.remove('vkb-active'); _inputEl = null; }
            if (typeof _editOverlay !== 'undefined' && _editOverlay) _editOverlay.classList.remove('vkb-active');

            const returnTo = _returnFocusEl;
            _returnFocusEl = null;
            if (restoreFocus) {
                setTimeout(() => { returnTo?.focus?.(); window.updateNavHint?.(); }, 180);
            } else {
                window.resetDoorpiGamepadInputState?.();
            }
            document.dispatchEvent(new CustomEvent('doorpi-vkb-closed', { detail: { input: closedInput } }));
            if (!immediate)
                setTimeout(() => { if (_el && !_el.classList.contains('visible')) _el.style.display = 'none'; }, 180);
        }

        function _cancelWithCallback() {
            const fn = _callbacks.onCancel ?? window._editModalClose;
            _forceClose();
            fn?.();
        }

        function _submitEnter() {
            _flushPendingAccent();
            if (window._doorpiVkbConfirmOverride?.() === true) {
                _forceClose();
                return;
            }
            const fn = _callbacks.onEnter ?? _callbacks.onOk ?? window._editModalSave;
            if (fn) {
                _forceClose();
                fn();
                return;
            }
            if (!_inputEl) {
                _forceClose();
                return;
            }
            const down = new KeyboardEvent('keydown', { bubbles: true, cancelable: true, key: 'Enter', code: 'Enter' });
            _inputEl.dispatchEvent(down);
            _inputEl.dispatchEvent(new KeyboardEvent('keyup', { bubbles: true, key: 'Enter', code: 'Enter' }));
            _forceClose();
        }

        function _physicalKey(key) {
            if (!_inputEl) return;
            if (key === 'Backspace') _pressKey('BKSP');
            else if (key === 'Enter') _pressKey('ENTER');
            else if (key === ' ') _pressKey('SPACE');
            else if (key?.length === 1) _inputCharacter(key);
            _renderPreview();
        }

        function _toggleLayer() {
            _pressKey(_mode === 'special' ? 'ABC' : 'SYM');
        }

        window.addEventListener('resize', () => {
            if (window._vkbIsOpen) _positionOverlay();
        });

        const _closeForPageTransition = () => {
            if (!window._vkbIsOpen) return;
            _forceClose({ restoreFocus: false });
        };
        window.addEventListener('pagehide', _closeForPageTransition);
        window.addEventListener('beforeunload', _closeForPageTransition);
        document.addEventListener('visibilitychange', () => {
            if (document.visibilityState === 'hidden') _closeForPageTransition();
        });

        return {
            open: _open,
            forceClose: _forceClose,
            cancel: _forceClose,
            physicalKey: _physicalKey,
            confirm: () => _pressKey('ENTER'),
            toggleShift: () => _setShiftVisual(!_shifted),
            toggleLayer: _toggleLayer,
            moveCursor: _moveCursor
        };
    })();

    const _TEXT_INPUT_TYPES = new Set(['text', 'search', 'email', 'password', 'url', 'tel', '']);
    const _NUMERIC_INPUT_TYPES = new Set(['number']);
    window._vkbIsNumericInput = (el) => {
        if (!el || el.tagName !== 'INPUT') return false;
        const type = (el.type || '').toLowerCase();
        const inputMode = (el.getAttribute('inputmode') || '').toLowerCase();
        return _NUMERIC_INPUT_TYPES.has(type)
            || inputMode === 'numeric'
            || inputMode === 'decimal'
            || el.dataset?.vkbMode === 'numeric';
    };
    window._vkbOpen = (el, callbacks) => {
        const opts = { ...((callbacks || el?._doorpiVkbCallbacks) || {}) };
        const allowProgrammatic = opts.allowProgrammatic === true;
        delete opts.allowProgrammatic;
        if (!allowProgrammatic && window._doorpiIsControllerActivation?.() !== true) return false;
        if (el?.dataset?.vkbDisabled === 'true') return false;
        if (el && el.tagName === 'INPUT') {
            const type = (el.type || '').toLowerCase();
            if (!_TEXT_INPUT_TYPES.has(type) && !window._vkbIsNumericInput(el)) return false;
        }
        if (!opts.mode && window._vkbIsNumericInput(el)) opts.mode = 'numeric';
        VKB.open(el, opts);
        return true;
    };
    window._vkbCancel = () => VKB.cancel();
    window._vkbConfirm = () => VKB.confirm();
    window._vkbForceClose = (options) => VKB.forceClose(options);
    window._vkbPhysicalKey = (k) => VKB.physicalKey(k);
    window._vkbToggleShift = () => VKB.toggleShift();
    window._vkbToggleLayer = () => VKB.toggleLayer();
    window._vkbMoveCursor = (dir) => VKB.moveCursor(dir);
    window._vkbClearFocus = () => {
        const el = document.activeElement;
        if (el && el.classList.contains('vkb-key')) el.blur();
    };
    window._vkbHasFocus = () => {
        const el = document.activeElement;
        return el && el.classList.contains('vkb-key');
    };

    const _tryOpenNumericVkb = (target, event = null) => {
        if (event && !window._doorpiShouldOpenVkbFromEvent?.(event)) return;
        const input = target?.closest?.('input');
        if (!input || !window._vkbIsNumericInput?.(input)) return;
        if (input.closest?.('.vkb-overlay')) return;
        if (window._vkbIsOpen) return;
        input.removeAttribute('readonly');
        window._vkbOpen?.(input, { mode: 'numeric' });
    };
    document.addEventListener('click', (e) => _tryOpenNumericVkb(e.target, e), true);

    function _esc(str) {
        return str.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;').replace(/"/g, '&quot;');
    }

    // =============================================================================
    // Indicador Flutuante (Menu Seta para Baixo)
    // =============================================================================

    (function initNavHint() {
        const navHint = document.createElement('div');
        navHint.id = 'navHintDown';
        navHint.innerHTML = `
            <svg width="24" height="24" viewBox="0 0 24 24" fill="none" xmlns="http://www.w3.org/2000/svg">
                <polyline points="6 9 12 15 18 9" stroke="rgba(255,255,255,0.45)" stroke-width="1.5" stroke-linecap="round" stroke-linejoin="round"/>
            </svg>
        `;
        document.body.appendChild(navHint);

        window.updateNavHint = function () {
            const hint = document.getElementById('navHintDown');
            if (!hint) return;

            if (window.isNavMenuOpen) {
                hint.classList.add('visible', 'nav-open');
                return;
            }

            hint.classList.remove('nav-open');

            const focused = document.activeElement;
            const isCard = focused?.classList?.contains('card') && !focused?.classList?.contains('add-card');
            const inGrid = focused?.closest('#gameGrid') || focused?.closest('#mediaGrid');

            const isOverlayOpen = window.isModalOpen || window.isSetupOpen ||
                window._vkbIsOpen || window.isGlobalLoading ||
                (typeof isCtxMenuOpen !== 'undefined' && isCtxMenuOpen) ||
                (typeof isEditModalOpen !== 'undefined' && isEditModalOpen);

            if (isOverlayOpen) {
                hint.classList.remove('visible');
                return;
            }
            hint.classList.toggle('visible', !!(isCard && inGrid));
        };

        document.addEventListener('focusin', window.updateNavHint);
        document.addEventListener('focusout', window.updateNavHint);
    })();

    // ── Fundo animado (blobs) — aparece quando não há hero ativo ──────────────────
    // ── Fundo animado (blobs) — Renderizado via GPU (Zero Stutter/Sem Pausas) ────
    window.ensureDoorpiHomeAmbient = function () {
        if (!window._doorpiUserSessionReady || document.getElementById('appBlobBg')) return;
        // 1. Remove qualquer canvas antigo para evitar lixo
        const oldCanvas = document.getElementById('appBlobBg');
        if (oldCanvas) oldCanvas.remove();

        // 2. Injeta as Animações CSS (Roda direto na Compositor Thread)
        const s = document.createElement('style');
        s.textContent = `
            #appBlobBg {
                position: fixed; inset: 0; width: 100%; height: 100%; z-index: -1;
                pointer-events: none; opacity: 0; transition: opacity 0.6s ease;
                background: #090b22; overflow: hidden;
            }
            .app-blob {
                position: absolute; border-radius: 50%;
                will-change: transform;
                animation-timing-function: ease-in-out;
                animation-iteration-count: infinite;
                animation-direction: alternate;
            }
            #appBlobVig,
            .app-blob-vig {
                position: absolute; inset: 0;
                background: radial-gradient(circle at 50% 50%, transparent 26%, rgba(0,0,18,0.54) 88%);
            }
            .app-blob.doorpi-from-intro {
                animation-name: doorpiBlobIntroToIdle !important;
                animation-duration: 4.4s !important;
                animation-delay: 0s !important;
                animation-iteration-count: 1 !important;
                animation-direction: normal !important;
                animation-fill-mode: both !important;
                animation-timing-function: cubic-bezier(0.16, 1, 0.3, 1) !important;
            }
            @keyframes doorpiBlobIntroToIdle {
                0% {
                    transform: translate3d(var(--intro-dx, 0px), var(--intro-dy, 0px), 0) scale(.96);
                    opacity: .18;
                }
                62% {
                    transform: translate3d(calc(var(--intro-dx, 0px) * .26), calc(var(--intro-dy, 0px) * .26), 0) scale(1);
                    opacity: .86;
                }
                100% {
                    transform: translate3d(0, 0, 0) scale(1);
                    opacity: 1;
                }
            }
        
            /* Movimentos contidos: cruzam a tela mas não escapam das bordas */
        
            /* ab1: Topo-Esquerdo. Vai pro centro e um pouco pra direita/baixo */
            @keyframes ab1 { 0% { transform: translate(0, 0); } 34% { transform: translate(42vw, 12vh); } 68% { transform: translate(68vw, 48vh); } 100% { transform: translate(24vw, 68vh); } }
        
            /* ab2: Topo-Direito. Vem pro centro/esquerda e desce */
            @keyframes ab2 { 0% { transform: translate(0, 0); } 30% { transform: translate(-38vw, 38vh); } 65% { transform: translate(-72vw, 18vh); } 100% { transform: translate(-26vw, 70vh); } }
        
            /* ab3: Fundo-Esquerdo. Sobe pro centro e direita */
            @keyframes ab3 { 0% { transform: translate(0, 0); } 37% { transform: translate(46vw, -32vh); } 70% { transform: translate(72vw, -18vh); } 100% { transform: translate(30vw, -62vh); } }
        
            /* ab4: Fundo-Direito. Sobe pro centro e esquerda */
            @keyframes ab4 { 0% { transform: translate(0, 0); } 32% { transform: translate(-44vw, -24vh); } 66% { transform: translate(-74vw, -54vh); } 100% { transform: translate(-34vw, -70vh); } }
        
            /* ab5: Lateral-Esquerda. Flutua pro meio e circula */
            @keyframes ab5 { 0% { transform: translate(0, 0); } 35% { transform: translate(50vw, -28vh); } 72% { transform: translate(72vw, 28vh); } 100% { transform: translate(30vw, 44vh); } }
        
            /* ab6: Lateral-Direita. Flutua pro meio e circula oposto */
            @keyframes ab6 { 0% { transform: translate(0, 0); } 38% { transform: translate(-46vw, 36vh); } 68% { transform: translate(-72vw, -20vh); } 100% { transform: translate(-30vw, -42vh); } }
        `;
        document.head.appendChild(s);

        // 3. Monta o HTML dos Blobs (Bolas puxadas mais pra dentro da tela)
        const container = document.createElement('div');
        container.id = 'appBlobBg';

        const blobDefs = [
            // Canto Superior Esquerdo
            { kf: 'ab1', dur: '70s', delay: '0s', top: '-18%', left: '-18%', w: '155vmin', h: '116vmin', color: '82,105,230' },
            // Canto Superior Direito
            { kf: 'ab2', dur: '82s', delay: '-12s', top: '-16%', left: '62%', w: '150vmin', h: '110vmin', color: '48,112,235' },
            // Canto Inferior Esquerdo
            { kf: 'ab3', dur: '92s', delay: '-7s', top: '60%', left: '-22%', w: '145vmin', h: '105vmin', color: '106,82,210' },
            // Canto Inferior Direito
            { kf: 'ab4', dur: '76s', delay: '-20s', top: '58%', left: '64%', w: '140vmin', h: '104vmin', color: '34,132,205' },
            // Lateral Esquerda (Meio)
            { kf: 'ab5', dur: '88s', delay: '-25s', top: '22%', left: '-24%', w: '136vmin', h: '98vmin', color: '118,92,220' },
            // Lateral Direita (Meio)
            { kf: 'ab6', dur: '66s', delay: '-15s', top: '28%', left: '72%', w: '132vmin', h: '96vmin', color: '42,145,200' },
        ];

        function getIntroOffsetForBlob(index) {
            const throwVectors = [
                [-118, -86],
                [112, -90],
                [-116, 94],
                [118, 96],
                [-142, 8],
                [142, -8]
            ];
            const [dx, dy] = throwVectors[index] || [0, 0];
            return { dx: `${dx}vw`, dy: `${dy}vh` };
        }

        function renderBlobLayerHtml(options = {}) {
            const fromIntro = !!options.fromIntro;
            const includeVigId = options.includeVigId !== false;
            const blobs = blobDefs.map((b, index) => {
                const offset = fromIntro ? getIntroOffsetForBlob(index) : { dx: '0px', dy: '0px' };
                return `
            <div class="app-blob${fromIntro ? ' doorpi-from-intro' : ''}" style="
                width:${b.w}; height:${b.h}; top:${b.top}; left:${b.left};
                background:radial-gradient(circle, rgba(${b.color},0.46) 0%, rgba(${b.color},0.18) 42%, transparent 72%);
                animation-name:${b.kf}; animation-duration:${fromIntro ? '4.4s' : b.dur}; animation-delay:${fromIntro ? '0s' : b.delay};
                --intro-dx:${offset.dx}; --intro-dy:${offset.dy};
            "></div>`;
            }).join('');
            return blobs + `<div ${includeVigId ? 'id="appBlobVig"' : ''} class="app-blob-vig"></div>`;
        }

        window.DoorpiBlobBackground = {
            renderInnerHtml: renderBlobLayerHtml,
            finishIntroArrival(root) {
                const scope = root || document;
                scope.querySelectorAll?.('.app-blob.doorpi-from-intro').forEach((blob, index) => {
                    const def = blobDefs[index] || blobDefs[0];
                    blob.classList.remove('doorpi-from-intro');
                    blob.style.animationName = def.kf;
                    blob.style.animationDuration = def.dur;
                    blob.style.animationDelay = def.delay;
                });
            }
        };

        container.innerHTML = renderBlobLayerHtml({ includeVigId: true });

        document.body.appendChild(container);

        // 4. Controle puramente por Opacidade
        let _blobShowTimer = null;
        let _blobHideTimer = null;

        function checkHeroState() {
            const selectingProfile = !window._doorpiUserSessionReady || document.body.classList.contains('user-picker-open');
            container.hidden = selectingProfile;
            if (selectingProfile) {
                if (_blobShowTimer) { clearTimeout(_blobShowTimer); _blobShowTimer = null; }
                container.style.opacity = '0';
                return;
            }
            const bgBlur = document.getElementById('bgBlur');
            const heroInactive = !bgBlur?.src || bgBlur.style.opacity === '0';

            if (heroInactive) {
                if (_blobHideTimer) { clearTimeout(_blobHideTimer); _blobHideTimer = null; }
                if (!_blobShowTimer) {
                    _blobShowTimer = setTimeout(() => {
                        _blobShowTimer = null;
                        const bg = document.getElementById('bgBlur');
                        if (!bg?.src || bg?.style.opacity === '0') {
                            container.style.opacity = '1';
                        }
                    }, 400);
                }
            } else {
                if (_blobShowTimer) { clearTimeout(_blobShowTimer); _blobShowTimer = null; }
                container.style.opacity = '0';
            }
        }

        window._startBlobBg = () => {
            if (!window._doorpiUserSessionReady || document.body.classList.contains('user-picker-open')) return;
            container.hidden = false;
            if (_blobHideTimer) { clearTimeout(_blobHideTimer); _blobHideTimer = null; }
            container.style.opacity = '1';
        };

        window._stopBlobBg = () => {
            if (_blobShowTimer) { clearTimeout(_blobShowTimer); _blobShowTimer = null; }
            container.style.opacity = '0';
        };

        const bgBlur = document.getElementById('bgBlur');
        if (bgBlur) {
            new MutationObserver(checkHeroState).observe(bgBlur, {
                attributes: true,
                attributeFilter: ['src', 'style']
            });
        }
        new MutationObserver(checkHeroState).observe(document.body, {
            attributes: true, attributeFilter: ['class']
        });

        const _origSwitch = window.switchHeroBackground;
        window.switchHeroBackground = function (...args) {
            _origSwitch?.(...args);
            setTimeout(checkHeroState, 0);
        };

        checkHeroState();
    };
    let _doorpiSessionTransitionVersion = 0;
    function _delay(ms) {
        return new Promise(resolve => setTimeout(resolve, ms));
    }

    function _nextFrame() {
        return new Promise(resolve => requestAnimationFrame(() => resolve()));
    }

    async function _afterFrames(count = 1) {
        for (let i = 0; i < count; i++) await _nextFrame();
    }

    function _getActiveHomeGrid() {
        const currentTab = (typeof window.getCurrentHomeTab === 'function') ? window.getCurrentHomeTab() : 'games';
        const gridId = typeof window.getHomeGridId === 'function'
            ? window.getHomeGridId(currentTab)
            : (currentTab === 'media' ? 'mediaGrid' : (currentTab === 'stores' ? 'storesGrid' : 'gameGrid'));
        return document.getElementById(gridId) || document.getElementById('gameGrid');
    }

    function _isImageReady(img) {
        if (!img || !img.src) return true;
        if (img.complete && img.naturalWidth > 0) return true;
        if (img.src.startsWith('data:image/svg+xml')) return true;
        return false;
    }

    function _waitImageReady(img, timeoutMs = 900) {
        if (_isImageReady(img)) return Promise.resolve();
        return new Promise(resolve => {
            let done = false;
            const finish = () => {
                if (done) return;
                done = true;
                img.removeEventListener('load', finish);
                img.removeEventListener('error', finish);
                resolve();
            };
            img.addEventListener('load', finish, { once: true });
            img.addEventListener('error', finish, { once: true });
            if (typeof img.decode === 'function') img.decode().then(finish).catch(() => { });
            setTimeout(finish, timeoutMs);
        });
    }

    async function _waitForDoorpiHomeReady(valid = () => true, deadline = performance.now() + 8000) {
        await _afterFrames(1);

        await window.DoorpiThemeSelection?.whenReady?.();

        // Add appears during clearGamesGrid too. Only the host's committed batch
        // distinguishes an empty library from one that has not rendered yet.
        let target = null;
        while (valid() && performance.now() < deadline) {
            const grid = _getActiveHomeGrid();
            const hasRenderableCard = !!grid?.querySelector('.card:not(.loading-card):not(.add-card)');
            const hasActiveLoadingCards = !!grid?.querySelector('.card.loading-card');
            target = window.DoorpiNavigation?.getEntryTarget?.('home') || null;
            const isHomeStillLoading = !!window.isSystemLoading || !!window.isGlobalLoading;
            const batch = window.getDoorpiGamesPresentation?.();
            const batchReady = batch?.committed && batch.profileId === String(window._doorpiCurrentUserId || '');
            const trulyEmpty = batchReady && batch.count === 0;

            if (batchReady && !isHomeStillLoading && target &&
                (hasRenderableCard || (trulyEmpty && !hasActiveLoadingCards))) break;
            target = null;
            await _delay(40);
        }
        if (!valid() || !target) return null;
        const preparedBatch = window.getDoorpiGamesPresentation?.();
        target.scrollIntoView?.({ behavior: 'instant', block: 'nearest', inline: 'nearest' });

        // Inicia o primeiro hero atrás da tela "Entrando", com uma espera curta:
        // artes ainda em download continuam sendo substituídas depois do fade.
        window.updateHomeFeatureStage?.(target);
        if (!target.classList.contains('add-card') && typeof switchHeroBackground === 'function') {
            const art = target.dataset;
            switchHeroBackground(art.staticVertical || art.vertical || '', null,
                art.staticHero || art.hero || art.staticHorizontal || art.horizontal || art.staticVertical || art.vertical || '',
                { prepareSession: true });
        }
        await _afterFrames(1);
        const visibleCards = [...(_getActiveHomeGrid()?.querySelectorAll('.card img, .store-card img') || [])]
            .filter(image => { const rect = image.getBoundingClientRect(); return rect.right > 0 && rect.left < window.innerWidth; });
        await Promise.all([
            ...visibleCards.map(image => _waitImageReady(image, 400)),
            _waitImageReady(document.getElementById('bgBlur'), 200),
            _waitImageReady(document.getElementById('heroImage'), 200),
            _waitImageReady(document.getElementById('gridBgImg'), 200)
        ]);
        await _afterFrames(1);
        if (!valid()) return null;
        if (preparedBatch !== window.getDoorpiGamesPresentation?.() || !target.isConnected)
            return performance.now() < deadline ? _waitForDoorpiHomeReady(valid, deadline) : null;
        return target;
    }

    function _focusDoorpiInteractiveTarget() {
        const userPicker = document.getElementById('doorpiUserPicker');
        if (userPicker?.style.display !== 'none' && document.body.classList.contains('user-picker-open')) {
            const active = document.activeElement;
            if (active && userPicker.contains(active) && active.offsetParent !== null) return true;
            if (typeof userPicker._doorpiFocusInitialCard === 'function')
                return userPicker._doorpiFocusInitialCard('auto');
        }

        if (!window.isDoorpiOverlayOpen?.()) {
            if (window.DoorpiNavigation) return window.DoorpiNavigation.enter('home');
            if (window.focusFeaturedCard?.() === true) return true;
        }

        const items = typeof getNavigableItems === 'function'
            ? getNavigableItems().filter(el =>
                el &&
                el.offsetWidth > 0 &&
                el.offsetHeight > 0 &&
                !el.disabled &&
                el.getAttribute('aria-disabled') !== 'true')
            : [];

        const target = items[0] || null;
        if (target) {
            target.focus();
            target.scrollIntoView?.({ behavior: 'instant', block: 'nearest', inline: 'nearest' });
            return document.activeElement === target;
        }

        return window.focusFeaturedCard?.() === true;
    }

    async function _waitForDoorpiInteractiveReady(data = {}) {
        _focusDoorpiInteractiveTarget();

        window.resetDoorpiGamepadInputState?.();
        try {
            postToHost({
                action: 'doorpiHomeInteractiveReady',
                mode: data.mode || '',
                activeTag: document.activeElement?.tagName || '',
                activeId: document.activeElement?.id || '',
                activeClass: document.activeElement?.className || '',
                activeRegion: window.DoorpiNavigation?.getRegionId?.() ?? null
            });
        } catch { }
    }

    function _runDeferredFirstRunTutorial() {
        if (!window._doorpiFirstRunTutorialDeferred) return false;
        window._doorpiFirstRunTutorialDeferred = false;
        return window.DoorpiFirstRunTutorial?.maybeShow?.() === true;
    }

    window._releaseDoorpiSessionInputNow = function (reason = '') {
        _doorpiSessionTransitionVersion++;
        window._doorpiSessionTransitionBlockUntil = 0;
        window._userSwitching = false;
        window._doorpiPointerSuppressUntil = 0;
        window._doorpiNativeDialogSuppressUntil = 0;
        window._doorpiGameInputSuppressedUntil = 0;
        window._doorpiIntroInputBlockUntil = 0;
        window.isGameLaunchActive = false;
        document.body.classList.remove('doorpi-session-transition');
        window.clearDoorpiInputQuarantine?.({ dropPending: true });
        const wrap = document.querySelector('.main-content-wrapper');
        if (wrap) {
            wrap.style.pointerEvents = '';
            if (wrap.style.opacity === '0') wrap.style.opacity = '1';
            if (wrap.style.transform) wrap.style.transform = '';
        }
        const logoutOverlay = document.getElementById('doorpiUserSwitchLogout');
        if (logoutOverlay) {
            logoutOverlay.classList.remove('visible');
            logoutOverlay.style.pointerEvents = 'none';
            logoutOverlay.style.display = 'none';
        }
        window.DoorpiIntro?.finishHandoff?.();
        window._setDoorpiHomeInteractionBlocked?.(false);
        requestAnimationFrame(() => {
            window.resetDoorpiGamepadInputState?.();
            _focusDoorpiInteractiveTarget();
            window.updateDoorpiTopClusterVisibility?.();
            try {
                postToHost({
                    action: 'doorpiHomeInteractiveReady',
                    mode: reason || 'session-input-released',
                    activeTag: document.activeElement?.tagName || '',
                    activeId: document.activeElement?.id || '',
                    activeClass: document.activeElement?.className || ''
                });
            } catch { }
        });
    };

    async function _completeUserSwitchInteraction(data = {}) {
        if (data._transitionVersion != null && data._transitionVersion !== _doorpiSessionTransitionVersion) return;
        if (data._transitionProfileId != null && data._transitionProfileId !== String(window._doorpiCurrentUserId || '')) return;
        window._doorpiSessionTransitionBlockUntil = 0;
        window._userSwitching = false;
        window._doorpiPointerSuppressUntil = 0;
        window._doorpiNativeDialogSuppressUntil = 0;
        window._doorpiGameInputSuppressedUntil = 0;
        window._doorpiIntroInputBlockUntil = 0;
        document.body.classList.remove('doorpi-session-transition');
        window.clearDoorpiInputQuarantine?.({ dropPending: true });
        window._setDoorpiHomeInteractionBlocked?.(false);

        window.scheduleDoorpiExtensionUpdateCheck?.();
        if (_runDeferredFirstRunTutorial()) {
            window.resetDoorpiGamepadInputState?.();
            return;
        }

        requestAnimationFrame(async () => {
            if (data._transitionVersion != null && data._transitionVersion !== _doorpiSessionTransitionVersion) return;
            if (data._transitionProfileId != null && data._transitionProfileId !== String(window._doorpiCurrentUserId || '')) return;
            await _waitForDoorpiInteractiveReady(data);
            if (data._transitionVersion != null && data._transitionVersion !== _doorpiSessionTransitionVersion) return;
            window.updateDoorpiTopClusterVisibility?.();
            scheduleDoorpiFocusRecovery?.();
            window.DoorpiUpdatePrompt?.evaluate?.();
        });
    }

    function _getUserSwitchOverlayCopy(mode = 'switch') {
        if (mode === 'initial') {
            return {
                mark: 'Conta',
                title: 'Entrando',
                sub: '',
            };
        }

        if (mode === 'delete') {
            return {
                mark: typeof t === 'function' ? t('sessionDeleteMark') : 'Conta',
                title: typeof t === 'function' ? t('sessionDeleteTitle') : 'Encerrando sessão para excluir',
                sub: typeof t === 'function' ? t('sessionDeleteSubtitle') : 'Fechando processos e preparando a exclusão desta conta',
            };
        }

        return {
            mark: typeof t === 'function' ? t('sessionTransitionMark') : 'Sessão',
            title: typeof t === 'function' ? t('sessionSwitchTitle') : 'Trocando sessão',
            sub: typeof t === 'function' ? t('logoutSubtitle') : 'Encerrando sessão atual',
        };
    }

    function _userSwitchAvatarHtml(user = {}) {
        const photo = user.PhotoBase64 || user.photoBase64 || '';
        const name = user.Name || user.name || '';
        const image = window._doorpiProfilePhotoMarkup?.(user, '', '') ||
            (photo ? `<img src="${escapeHtml(_normalizeUserPhotoSrc(photo))}" alt="">` : '');
        if (image || user.PhotoSourceUrl) return `<div class="logout-avatar">${image}</div>`;
        const initial = (name || 'D').trim().charAt(0).toUpperCase() || 'D';
        return `<div class="logout-avatar logout-avatar-fallback">${escapeHtml(initial)}</div>`;
    }

    function _normalizeUserPhotoSrc(photo) {
        const value = String(photo || '').trim();
        if (!value) return '';
        if (/^(data:|blob:|https?:)/i.test(value)) return value;
        if (value.startsWith('/9j/')) return `data:image/jpeg;base64,${value}`;
        if (value.startsWith('UklGR')) return `data:image/webp;base64,${value}`;
        if (value.startsWith('R0lGOD')) return `data:image/gif;base64,${value}`;
        return `data:image/png;base64,${value}`;
    }
    window._doorpiUserPhotoSrc = _normalizeUserPhotoSrc;

    function _profilePhotoMarkup(user = {}, className = '', alt = '') {
        const photo = user.PhotoBase64 || user.photoBase64 || '';
        const localSrc = /^(https?:|blob:)/i.test(String(photo)) ? '' : _normalizeUserPhotoSrc(photo);
        const remoteCandidate = user.AvatarFromGame
            ? user.GameAvatarUrl || (/^https:\/\//i.test(String(photo)) ? photo : '')
            : (user.PhotoSourceUrl || (/^https:\/\//i.test(String(photo)) ? photo : ''));
        let remoteSrc = '';
        try {
            const parsed = new URL(String(remoteCandidate || ''));
            if (parsed.protocol === 'https:') remoteSrc = parsed.href;
        } catch { }

        const src = user.AvatarFromGame ? (remoteSrc || localSrc) : (localSrc || remoteSrc);
        if (!src) return '';
        const attr = value => String(value || '').replace(/[&<>"']/g, char => ({
            '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;'
        }[char]));
        return `<img${className ? ` class="${attr(className)}"` : ''} src="${attr(src)}" alt="${attr(alt)}" data-doorpi-profile-photo="true" data-doorpi-photo-url="${attr(remoteSrc)}" data-doorpi-photo-local="${attr(localSrc)}">`;
    }
    window._doorpiProfilePhotoMarkup = _profilePhotoMarkup;

    document.addEventListener('error', event => {
        const image = event.target;
        if (!(image instanceof HTMLImageElement) || image.dataset.doorpiProfilePhoto !== 'true') return;
        const localSrc = image.dataset.doorpiPhotoLocal || '';
        if (localSrc && image.src !== localSrc) {
            image.src = localSrc;
            return;
        }
        image.hidden = true;
    }, true);

    window.addEventListener('online', () => {
        document.querySelectorAll('img[data-doorpi-profile-photo="true"][data-doorpi-photo-url]')
            .forEach(image => {
                const remoteSrc = image.dataset.doorpiPhotoUrl || '';
                if (remoteSrc && (image.hidden || !image.dataset.doorpiPhotoLocal) && image.src !== remoteSrc) {
                    image.hidden = false;
                    image.src = remoteSrc;
                }
            });
    });

    function _ensureUserSwitchLogoutOverlay(mode = 'switch', user = {}) {
        const copy = _getUserSwitchOverlayCopy(mode);
        const userName = String(user.Name || user.name || '').trim();
        const markText = userName || copy.mark;
        let overlay = document.getElementById('doorpiUserSwitchLogout');
        if (!overlay) {
            overlay = document.createElement('div');
            overlay.id = 'doorpiUserSwitchLogout';
            overlay.innerHTML = `
                <div class="logout-title">${copy.title}</div>
                <div class="logout-mark">${escapeHtml(markText)}</div>
                <div class="logout-avatar-slot">${_userSwitchAvatarHtml(user)}</div>
                <div class="logout-sub"${copy.sub ? '' : ' hidden'}>${copy.sub}</div>
                <div class="logout-spinner" aria-hidden="true"></div>
            `;
            document.body.appendChild(overlay);
        } else {
            const mark = overlay.querySelector('.logout-mark');
            const title = overlay.querySelector('.logout-title');
            const sub = overlay.querySelector('.logout-sub');
            const avatar = overlay.querySelector('.logout-avatar-slot');
            if (avatar) avatar.innerHTML = _userSwitchAvatarHtml(user);
            if (mark) mark.textContent = markText;
            if (title) title.textContent = copy.title;
            if (sub) { sub.textContent = copy.sub; sub.hidden = !copy.sub; }
        }
        overlay.dataset.profileId = String(user.Id || user.id || '');
        overlay.dataset.transitionMode = mode;
        return overlay;
    }

    function _userSwitchFadeOut(data = {}) {
        _doorpiSessionTransitionVersion++;
        if (data.showTransition === false) return;
        if (!data.reuseCurrentLibrary) window.resetDoorpiGamesPresentation?.();
        closeUserPinPrompt({ immediate: true, restoreFocus: false });
        // Limpa o hero na hora, sem delay, e bloqueia novos switches
        window._userSwitching = true;
        document.body.classList.add('doorpi-session-transition');
        window._doorpiAllowLibraryRenderDuringSessionTransition = true;
        window._userSwitchStartedAt = performance.now();
        window._stopSystemAudio?.();
        _currentBgSrc = '';
        if (typeof _heroReqId !== 'undefined') _heroReqId++;

        const heroImg = document.getElementById('heroImage');
        const bgBlur = document.getElementById('bgBlur');
        const logoEl = document.getElementById('gameLogo');
        const gridBg = document.getElementById('gridBgImg');

        if (heroImg) heroImg.style.opacity = '0';
        if (bgBlur) { bgBlur.style.opacity = '0'; bgBlur.removeAttribute('src'); }
        if (logoEl) logoEl.classList.remove('visible');
        if (gridBg) gridBg.removeAttribute('src');
        window._stopBlobBg?.();
        window.DoorpiIntro?.startUserPickerAmbient?.();
        window.DoorpiIntro?.freezeUserPickerAmbient?.();

        const userPicker = document.getElementById('doorpiUserPicker');
        if (userPicker?.style.display !== 'none') userPicker.classList.add('doorpi-switching-out');

        const logoutOverlay = _ensureUserSwitchLogoutOverlay(data.mode || 'switch', data.user || window._doorpiProfile || {});
        logoutOverlay.classList.remove('home-entry-recovery', 'doorpi-manager-overlay');
        logoutOverlay.querySelector('.logout-recovery-actions')?.remove();
        logoutOverlay.querySelector('.logout-spinner').hidden = false;
        logoutOverlay.style.display = 'flex';
        logoutOverlay.style.pointerEvents = 'auto';
        window._setDoorpiHomeInteractionBlocked?.(true);
        logoutOverlay.classList.add('visible');

        const wrap = document.querySelector('.main-content-wrapper');
        if (!wrap) return;
        wrap.style.opacity = '0';
        wrap.style.transform = 'scale(0.97) translateY(-10px)';
        wrap.style.pointerEvents = 'none';
    }

    window.isDoorpiHomeEntryRecoveryOpen = () => {
        const overlay = document.getElementById('doorpiUserSwitchLogout');
        return !!overlay && overlay.style.display !== 'none' && overlay.classList.contains('home-entry-recovery');
    };

    function _showDoorpiHomeEntryRecovery(data, valid) {
        if (!valid()) return;
        const overlay = document.getElementById('doorpiUserSwitchLogout');
        if (!overlay) return;
        overlay.style.display = 'flex'; overlay.style.pointerEvents = 'auto';
        overlay.classList.add('visible', 'home-entry-recovery', 'doorpi-manager-overlay');
        overlay.querySelector('.logout-sub').textContent = t('sessionHomePrepareError');
        overlay.querySelector('.logout-sub').hidden = false;
        overlay.querySelector('.logout-spinner').hidden = true;
        overlay.querySelector('.logout-recovery-actions')?.remove();
        const actions = document.createElement('div'); actions.className = 'logout-recovery-actions';
        const retry = document.createElement('button'); retry.textContent = t('sessionHomePrepareRetry');
        retry.onclick = () => { if (valid()) void _userSwitchFadeIn({ ...data, _delayed: true }); };
        actions.appendChild(retry);
        if (Array.isArray(window._doorpiUsers) && window._doorpiUsers.length) {
            const back = document.createElement('button'); back.textContent = t('sessionHomePrepareProfiles');
            back.dataset.recoveryAction = 'profiles';
            back.onclick = () => {
                if (!valid()) return;
                _doorpiSessionTransitionVersion++; window._userSwitching = false;
                document.body.classList.remove('doorpi-session-transition');
                overlay.classList.remove('visible', 'home-entry-recovery', 'doorpi-manager-overlay');
                overlay.style.display = 'none';
                window.DoorpiIntro?.resumeUserPickerAmbient?.();
                showUserPicker(window._doorpiUsers, true);
            };
            actions.appendChild(back);
        }
        overlay.appendChild(actions); retry.focus();
    }

    async function _userSwitchFadeIn(data = {}) {
        if (data._transitionVersion != null && data._transitionVersion !== _doorpiSessionTransitionVersion) return;
        if (data._transitionProfileId != null && data._transitionProfileId !== String(window._doorpiCurrentUserId || '')) return;
        if (data.mode === 'initial' && data.showTransition !== false && !window._userSwitching)
            _userSwitchFadeOut({ mode: 'initial', user: window._doorpiProfile || {}, reuseCurrentLibrary: true });
        const version = data._transitionVersion ?? _doorpiSessionTransitionVersion;
        const profile = data._transitionProfileId ?? String(window._doorpiCurrentUserId || '');
        const valid = () => version === _doorpiSessionTransitionVersion && profile === String(window._doorpiCurrentUserId || '');
        if (!valid()) return;
        data = { ...data, _transitionVersion: version, _transitionProfileId: profile };
        const shouldShowTransition = data.showTransition !== false && window._userSwitching;
        const shouldRestartAudio = !!data.restartAudio;
        const resumeTransitionAudio = () => {
            window._isDoorpiFocused = true;
            window.isDoorpiFocused = true;
            if (shouldRestartAudio) window._restartSystemAudioForNewSession?.();
            else window._startSystemAudio?.(true);
        };

        if (shouldShowTransition && data.mode === 'delete' && !data._delayed) {
            const minVisibleMs = Number.isFinite(data.minVisibleMs) ? data.minVisibleMs : 900;
            const elapsed = performance.now() - (window._userSwitchStartedAt || performance.now());
            if (elapsed < minVisibleMs) {
                setTimeout(() => _userSwitchFadeIn({ ...data, _delayed: true }), minVisibleMs - elapsed);
                return;
            }
        }

        if (!shouldShowTransition) {
            const wrap = document.querySelector('.main-content-wrapper');
            if (wrap) {
                wrap.style.opacity = '1';
                wrap.style.transform = '';
                wrap.style.pointerEvents = '';
                wrap.style.removeProperty('transition');
            }
            const logoutOverlay = document.getElementById('doorpiUserSwitchLogout');
            if (logoutOverlay) {
                logoutOverlay.classList.remove('visible');
                logoutOverlay.style.pointerEvents = 'none';
                setTimeout(() => {
                    if (!logoutOverlay.classList.contains('visible')) {
                        logoutOverlay.style.display = 'none';
                    }
                }, 300);
            }
            resumeTransitionAudio();
            window._doorpiAllowLibraryRenderDuringSessionTransition = false;
            window._setDoorpiHomeInteractionBlocked?.(false);
            window.DoorpiIntro?.finishHandoff?.();
            await _completeUserSwitchInteraction(data);
            return;
        }

        const minVisibleMs = Number.isFinite(data.minVisibleMs)
            ? data.minVisibleMs
            : (data.mode === 'delete' ? 900 : 0);
        const elapsed = performance.now() - (window._userSwitchStartedAt || performance.now());
        if (!data._delayed && elapsed < minVisibleMs) {
            setTimeout(() => _userSwitchFadeIn({ ...data, _delayed: true }), minVisibleMs - elapsed);
            return;
        }

        const userPicker = document.getElementById('doorpiUserPicker');
        const returnToRequiredUserPicker =
            data.mode === 'delete' &&
            userPicker?.style.display !== 'none' &&
            userPicker?.dataset.required === 'true';
        if (returnToRequiredUserPicker) {
            window._doorpiSessionTransitionBlockUntil = 0;
            window._userSwitching = false;
            window._doorpiPointerSuppressUntil = 0;
            window._doorpiNativeDialogSuppressUntil = 0;
            window._doorpiGameInputSuppressedUntil = 0;
            window._doorpiIntroInputBlockUntil = 0;
            document.body.classList.remove('doorpi-session-transition');
            userPicker.classList.remove('doorpi-switching-out');

            const wrap = document.querySelector('.main-content-wrapper');
            if (wrap) {
                wrap.style.opacity = '0';
                wrap.style.transform = '';
                wrap.style.pointerEvents = 'none';
                wrap.style.removeProperty('transition');
            }

            const logoutOverlay = document.getElementById('doorpiUserSwitchLogout');
            if (logoutOverlay) {
                logoutOverlay.classList.remove('visible');
                logoutOverlay.style.pointerEvents = 'none';
                setTimeout(() => {
                    if (!logoutOverlay.classList.contains('visible')) logoutOverlay.style.display = 'none';
                }, 300);
            }

            window._doorpiAllowLibraryRenderDuringSessionTransition = false;
            window._setDoorpiHomeInteractionBlocked?.(false);
            window.DoorpiIntro?.resumeUserPickerAmbient?.();
            resumeTransitionAudio();
            window.clearDoorpiInputQuarantine?.({ dropPending: true });

            requestAnimationFrame(() => requestAnimationFrame(() => {
                userPicker._doorpiFocusInitialCard?.('auto');
                window.resetDoorpiGamepadInputState?.();
                window.updateDoorpiTopClusterVisibility?.();
            }));
            return;
        }

        const wrap = document.querySelector('.main-content-wrapper');
        const ui = document.getElementById('doorpi-app-ui');
        const logoutOverlay = document.getElementById('doorpiUserSwitchLogout');
        if (ui) { ui.style.transition = 'none'; ui.style.display = 'block'; ui.style.opacity = '1'; }
        if (logoutOverlay) {
            logoutOverlay.classList.remove('home-entry-recovery', 'doorpi-manager-overlay');
            logoutOverlay.querySelector('.logout-recovery-actions')?.remove();
            logoutOverlay.querySelector('.logout-spinner').hidden = false;
            const sub = logoutOverlay.querySelector('.logout-sub');
            sub.textContent = _getUserSwitchOverlayCopy(logoutOverlay.dataset.transitionMode || data.mode).sub;
            sub.hidden = !sub.textContent;
        }
        window._setDoorpiHomeInteractionBlocked?.(true);
        const target = await _waitForDoorpiHomeReady(valid);
        if (!valid()) return;
        if (!wrap || !target) { _showDoorpiHomeEntryRecovery(data, valid); return; }

        const reducedMotion = window.matchMedia?.('(prefers-reduced-motion: reduce)').matches;
        const remaining = reducedMotion ? 0 : Math.max(0, 120 - (performance.now() - (window._userSwitchStartedAt || 0)));
        if (remaining) await _delay(remaining);
        if (!valid()) return;
        wrap.style.setProperty('transition', 'none', 'important');
        wrap.style.opacity = '0'; wrap.style.transform = 'translateY(4px)';
        void wrap.offsetWidth;
        wrap.style.setProperty('transition', reducedMotion ? 'none' : 'opacity .12s ease, transform .18s cubic-bezier(.22,1,.36,1)', 'important');
        wrap.style.opacity = '1'; wrap.style.transform = 'none';
        window.DoorpiIntro?.finishHandoff?.({ fadeMs: reducedMotion ? 0 : 180 });
        logoutOverlay?.classList.remove('visible');
        // Keep input/inert locked during the crossfade, not just during loading.
        if (!reducedMotion) await _delay(180);
        if (!valid()) return;
        if (logoutOverlay) { logoutOverlay.style.display = 'none'; logoutOverlay.style.pointerEvents = 'none'; }
        window._userSwitching = false;
        document.body.classList.remove('doorpi-session-transition');
        window._setDoorpiHomeInteractionBlocked?.(false);
        if (!window.DoorpiNavigation?.enter('home')) {
            window._userSwitching = true; document.body.classList.add('doorpi-session-transition');
            window._setDoorpiHomeInteractionBlocked?.(true);
            _showDoorpiHomeEntryRecovery(data, valid); return;
        }
        wrap.style.removeProperty('transition'); wrap.style.transform = '';
        window._doorpiAllowLibraryRenderDuringSessionTransition = false;
        resumeTransitionAudio();
        await _completeUserSwitchInteraction(data);
    }

    function clearLoadingCards(tab = 'games') {
        const gridId = tab === 'games' ? 'gameGrid' : 'mediaGrid';
        const grid = document.getElementById(gridId);
        if (!grid) return;
        grid.querySelectorAll('.card.loading-card').forEach(c => c.remove());
    }
    function clearHero(instant = false) {
        const isNavMenuActive =
            document.body.classList.contains('nav-menu-active') ||
            document.body.classList.contains('nav-menu-closing') ||
            window.isNavMenuOpen;
 
        if (isNavMenuActive && !instant) return;

        if (window._heroCleanupTimer) {
            clearTimeout(window._heroCleanupTimer);
            window._heroCleanupTimer = null;
        }

        const doClear = () => {
            const bgBlur = document.getElementById('bgBlur');
            const heroImg = document.getElementById('heroImage');
            const logoEl = document.getElementById('gameLogo');
            const gridBgImg = document.getElementById('gridBgImg');

            if (bgBlur) { bgBlur.style.opacity = '0'; bgBlur.removeAttribute('src'); }
            if (heroImg) { heroImg.style.opacity = '0'; }
            window.clearHomeFeatureLogo?.();
            window.DoorpiHomeTrophies?.setCard(null);
            if (logoEl) { logoEl.classList.remove('visible'); logoEl.style.opacity = ''; }
            if (gridBgImg) { gridBgImg.style.opacity = '0'; gridBgImg.removeAttribute('src'); }

            cancelHeroTransition(); 

            _currentBgSrc = '';
            if (typeof _heroReqId !== 'undefined') _heroReqId++;
        };

        if (instant === true) {
            doClear();
        } else {
            window._heroCleanupTimer = setTimeout(doClear, 80);
        }
    }
    // Moving to Add or the system controls keeps the last selection's artwork.
    // Session resets and screen changes still clear it explicitly through clearHero.


    // ══════════════════════════════════════════════════════════════════════════
    // View: Aplicativos (App Web + Executável)
    // ══════════════════════════════════════════════════════════════════════════

    let _activeMediaSubtab = 'web';

    function _initMediaAppsView() {
        _switchMediaSubtab(_activeMediaSubtab);

        document.getElementById('mediaAppSubtabs')
            ?.querySelectorAll('.subtab')
            .forEach(btn => {
                const fresh = btn.cloneNode(true);
                btn.replaceWith(fresh);
                fresh.addEventListener('click', () => _switchMediaSubtab(fresh.dataset.subtab));
            });
    }

    function _switchMediaSubtab(subtab) {
        _activeMediaSubtab = subtab;

        document.querySelectorAll('#mediaAppSubtabs .subtab').forEach(b =>
            b.classList.toggle('active', b.dataset.subtab === subtab));

        document.getElementById('subview-web')?.classList.toggle('hidden', subtab !== 'web');
        document.getElementById('subview-web')?.classList.toggle('active', subtab === 'web');
        document.getElementById('subview-exe')?.classList.toggle('hidden', subtab !== 'exe');
        document.getElementById('subview-exe')?.classList.toggle('active', subtab === 'exe');

        if (subtab === 'web') {
            _renderWebAppActions();
            _modalReady = true;
            setTimeout(() => document.getElementById('webAppNameInput')?.focus(), 150);
        } else {
            _renderExeAppModal();

            setTimeout(() => {
                const firstApp = document.querySelector('#appListMedia .app-item');
                if (firstApp) firstApp.focus();
                else document.getElementById('btnSearchMedia')?.focus();
            }, 150);
        }
    }

    // ← ADICIONAR AQUI, logo após o } acima
    window._cycleMediaSubtab = function (delta) {
        const tabs = ['web', 'exe'];
        const currentIdx = tabs.indexOf(_activeMediaSubtab || 'web');
        const nextIdx = (currentIdx + delta + tabs.length) % tabs.length;
        _switchMediaSubtab(tabs[nextIdx]);
    };

    function _renderWebAppActions() {
        const bar = document.getElementById('mediaAppActions');
        bar.innerHTML = `
            <div class="action-buttons">
                <button class="modal-btn primary" id="btnAddWebApp" tabindex="0" data-gamepad-hint="start">
                    <span data-i18n="btnAddWebApp">${t('btnAddWebApp')}</span>
                </button>
                <button class="modal-btn cancel" id="btnCancelWebApp" tabindex="0" data-gamepad-hint="cancel">
                    <span data-i18n="btnCancelLabel">${t('btnCancelLabel')}</span>
                </button>
            </div>`;

        document.getElementById('btnAddWebApp').addEventListener('click', _submitWebApp);
        document.getElementById('btnCancelWebApp').addEventListener('click', closeModal);

        const btnPaste = document.getElementById('btnWebAppPaste');
        if (btnPaste) {
            const freshBtn = btnPaste.cloneNode(true);
            btnPaste.replaceWith(freshBtn);

            freshBtn.addEventListener('click', () => {
                window._isPastingWebAppUrl = true;
                postToHost({ action: 'readClipboard' });
            });
        }

        const btnBrowser = document.getElementById('btnWebAppBrowser');
        if (btnBrowser) {
            const freshBtn = btnBrowser.cloneNode(true);
            btnBrowser.replaceWith(freshBtn);

            freshBtn.addEventListener('click', () => {
                postToHost({ action: 'openWebAppBrowserCapture' });
            });
        }

        ['webAppNameInput', 'webAppUrlInput'].forEach(id => {
            const input = document.getElementById(id);
            if (!input) return;

            input.removeAttribute('readonly');
            input.setAttribute('tabindex', '0');

            const fresh = input.cloneNode(true);
            input.replaceWith(fresh);

            fresh.addEventListener('focus', () => { if (!window._vkbIsOpen) fresh.style.caretColor = ''; });
            fresh.addEventListener('blur', () => { if (!window._vkbIsOpen) fresh.style.caretColor = 'transparent'; });
            fresh.addEventListener('click', (event) => {
                if (!window._doorpiShouldOpenVkbFromEvent?.(event)) return;
                if (!window._vkbIsOpen) window._vkbOpen?.(fresh);
            });

        });

        if (typeof updateGamepadUI === 'function') updateGamepadUI(isGamepadConnected, _controllerType);
    }

    function _submitWebApp() {
        const nameInput = document.getElementById('webAppNameInput');
        const urlInput = document.getElementById('webAppUrlInput');
        const hint = document.getElementById('webAppHint');

        const name = nameInput?.value.trim() || '';
        let url = urlInput?.value.trim() || '';

        nameInput?.classList.remove('error');
        urlInput?.classList.remove('error');
        if (hint) { hint.textContent = ''; hint.classList.remove('error'); }

        if (!name) {
            nameInput?.classList.add('error');
            nameInput?.focus();
            if (hint) {
                hint.textContent = t('webAppErrorName');
                hint.classList.add('error');
            }
            return;
        }

        if (!url || url === 'https://' || url === 'http://') {
            urlInput?.classList.add('error');
            urlInput?.focus();
            if (hint) {
                hint.textContent = t('webAppErrorUrl');
                hint.classList.add('error');
            }
            return;
        }

        if (!/^https?:\/\//i.test(url)) {
            url = 'https://' + url;
        }

        // Adiciona ao set de IDs para marcar como "novo"
        window.newGameIdsThisSession.add(url);
        // Mostra 1 skeleton para o webapp que será adicionado
        showLoadingCards(1, 'media');
        postToHost({ action: 'addWebApp', name, url });
        closeModal(); // Fecha o modal imediatamente
    }

    function _shakeWebField(inputId, hintEl, msg) {
        const input = document.getElementById(inputId);
        if (!input) return;
        input.classList.add('error');
        input.addEventListener('input', () => input.classList.remove('error'), { once: true });
        if (hintEl) { hintEl.textContent = msg; hintEl.classList.add('error'); }
    }

    function _renderExeAppModal() {
        const bar = document.getElementById('mediaAppActions');
        bar.innerHTML = `
            <div class="selection-counter" id="selectionCounterMedia">
                <span class="counter-dot"></span>
                <span id="selectionCounterMediaText"></span>
            </div>
            <div class="action-buttons">
                <button class="modal-btn primary" id="btnConfirmAddMedia" tabindex="0" data-gamepad-hint="start">
                    <span data-i18n="btnConfirmLabel">${t('btnConfirmLabel')}</span>
                </button>
                <button class="modal-btn secondary" id="btnSearchMedia" tabindex="0" data-gamepad-hint="triangle">
                    <span data-i18n="btnSearchLabel">${t('btnSearchLabel')}</span>
                </button>
                <button class="modal-btn cancel" id="btnCancelAddMedia" tabindex="0" data-gamepad-hint="cancel">
                    <span data-i18n="btnCancelLabel">${t('btnCancelLabel')}</span>
                </button>
            </div>`;

        document.getElementById('btnCancelAddMedia').addEventListener('click', closeModal);
        document.getElementById('btnSearchMedia').addEventListener('click', () => window.openManualMediaAppDialog?.());
        document.getElementById('btnConfirmAddMedia').addEventListener('click', () => {
            const selected = Array.from(
                document.querySelectorAll('#appListMedia .app-item.selected')
            ).map(el => ({ Name: el.dataset.name, Path: el.dataset.path, LaunchUrl: el.dataset.launch, IconBase64: el.dataset.iconBase64 || '' }));

            if (selected.length > 0) {
                selected.forEach(app => newGameIdsThisSession.add(app.LaunchUrl || app.Path));
                postToHost({ action: 'addSelectedMediaApps', apps: selected });
                showLoadingCards(selected.length, 'media');
                closeModal(); // Fecha instantaneamente
            } else {
                closeModal();
            }
        });

        const availableApps = allInstalledApps.filter(a => (a.AddedTo || a.addedTo) !== 'game');
        _populateExeList(availableApps);
        _modalReady = true;

        if (typeof updateGamepadUI === 'function') updateGamepadUI(isGamepadConnected, _controllerType);
    }

    window.openManualMediaAppDialog = function () {
        if (window._doorpiNativeDialogPending) return;
        window._doorpiNativeDialogPending = true;
        window.setInlineScanStatus?.(true, t('inlineScanWaitingWindows'));
        window._doorpiSuppressNativeDialogPointer?.(10 * 60 * 1000);
        window.quarantineDoorpiGamepadActions?.(300);
        postToHost({
            action: 'browseManualMedia',
            dialogTitle: t('dlgBrowseTitle'),
            dialogFilter: t('dlgBrowseFilter'),
            loadingTitle: t('loadingAddingGame'),
            loadingSub: t('loadingFetchingCovers'),
            errorMsg: t('msgErrorOpenFile')
        });
    };

    function _populateExeList(apps) {
        const appList = document.getElementById('appListMedia');
        if (!appList) return;

        if (!apps || apps.length === 0) {
            appList.innerHTML = `
            <div class="app-scan-empty">
                <div class="app-scan-pulse"></div>
                <div>
                    <strong>Procurando aplicativos executáveis</strong>
                    <span>Os resultados aparecem aqui assim que a leitura terminar.</span>
                </div>
            </div>`;
            return;
        }

        _syncModalAppList(appList, apps, {
            media: true,
            counterId: 'selectionCounterMedia',
            textId: 'selectionCounterMediaText'
        });
        if (false) {
        appList.innerHTML = apps.map(app => {
            const icon = app.IconBase64 || app.iconBase64;
            const name = app.Name || app.name;
            const path = app.Path || app.path;
            const launch = app.LaunchUrl || app.launchUrl || '';
            const source = app.Source || app.source;
            const isAdded = app.IsAdded === true || app.isAdded === true;

            return `
            <div class="app-item ${isAdded ? 'already-added' : ''}" ${isAdded ? '' : 'tabindex="0"'}
                 data-path="${path.replace(/\\/g, '\\\\')}"
                 data-launch="${launch}"
                 data-name="${name.replace(/"/g, '&quot;')}" data-icon-base64="${icon || ''}">
                ${icon ? `<img class="app-icon" src="data:image/png;base64,${icon}" />` : ''}
                <div class="app-item-info">
                    <span class="app-name">${name}</span>
                </div>
                ${getPlatformBadge(source)}
            </div>`;
        }).join('');

        appList.querySelectorAll('.app-item:not(.already-added)').forEach(item =>
            item.addEventListener('click', function () {
                this.classList.toggle('selected');
                const count = appList.querySelectorAll('.app-item.selected').length;
                const counter = document.getElementById('selectionCounterMedia');
                const text = document.getElementById('selectionCounterMediaText');
                if (text) text.innerText = count === 1 ? t('selectedOne') : t('selectedMany', count);
                counter?.classList.toggle('visible', count > 0);
            })
        );
        }
    }

    // Solicita o status de atualizações de extensões após o carregamento inicial da UI
    const GameLaunchOverlay = (() => {
        const overlay = document.getElementById('gameLaunchOverlay');
        const bg = document.getElementById('overlayBg');
        const artBox = document.getElementById('gameArtBox');
        const nameEl = document.getElementById('overlayGameName');
        const statusEl = document.getElementById('overlayStatusText');
        const contextEl = document.getElementById('overlayLaunchContext');
        const errTitle = document.getElementById('overlayErrorTitle');
        const errSub = document.getElementById('overlayErrorSub');

        // --- Injeção do Estilo Visual do Botão de Cancelar ---
        (function injectLaunchOverlayStyles() {
            const s = document.createElement('style');
            s.textContent = `
                #overlayCancelLaunchBtn {
                    background: rgba(255, 255, 255, 0.11);
                    border: 1px solid rgba(255, 255, 255, 0.28);
                    border-radius: 9px;
                    color: rgba(255, 255, 255, 0.9);
                    font-family: inherit;
                    font-size: clamp(0.85rem, 1vw, 1.05rem);
                    font-weight: 600;
                    padding: 12px 28px;
                    cursor: pointer;
                    outline: none;
                    transition: transform 0.18s ease, background 0.18s ease, color 0.18s ease, border-color 0.18s ease, box-shadow 0.18s ease;
                    display: inline-flex;
                    align-items: center;
                    justify-content: center;
                    gap: 12px;
                    margin-top: 28px;
                    pointer-events: all;
                }
                #overlayCancelLaunchBtn:focus,
                #overlayCancelLaunchBtn:hover {
                    background: #ffffff;
                    color: #16202e;
                    border-color: #ffffff;
                    transform: translateY(-2px);
                    box-shadow: 0 10px 28px rgba(4, 8, 15, 0.28);
                }
                /* O botÃ£o focado Ã© branco; mantÃ©m o A legÃ­vel sem voltar para
                   a paleta colorida antiga. */
                #overlayCancelLaunchBtn:focus .gp-hint,
                #overlayCancelLaunchBtn:hover .gp-hint {
                    background: #090a14 !important;
                    border-color: #090a14 !important;
                    color: #ffffff !important;
                    box-shadow: none !important;
                }
                #overlayCancelLaunchBtn:active {
                    transform: translateY(0);
                    box-shadow: none;
                }
                #gameLaunchOverlay.execution-lock-visible #overlayCancelLaunchBtn,
                #gameLaunchOverlay.execution-lock-visible #overlayDismissBtn {
                    display: none !important;
                }
                #executionLockActions {
                    display: none;
                    flex-wrap: wrap;
                    align-items: center;
                    justify-content: center;
                    gap: clamp(8px, .8vw, 18px);
                    width: 100%;
                    margin-top: 18px;
                    pointer-events: all;
                }
                #gameLaunchOverlay.execution-lock-visible #executionLockActions {
                    display: flex;
                }
                #gameLaunchOverlay.execution-lock-visible .status-running {
                    justify-content: center;
                    min-height: 0;
                    gap: 0;
                }
                #executionLockActions .lock-action {
                    box-sizing: border-box;
                    min-width: min(100%, calc(210 * var(--doorpi-shell-unit)));
                    max-width: 100%;
                    min-height: max(48px, calc(56 * var(--doorpi-shell-unit)));
                    display: grid;
                    grid-template-columns: auto minmax(0, 1fr) auto;
                    align-items: center;
                    gap: max(9px, calc(12 * var(--doorpi-shell-unit)));
                    border: 1px solid var(--doorpi-shell-edge);
                    border-radius: clamp(5px, .4vw, 9px);
                    background: var(--doorpi-shell-surface);
                    color: var(--doorpi-shell-ink);
                    font-family: inherit;
                    font-size: max(17px, calc(20 * var(--doorpi-shell-unit)));
                    font-weight: 550;
                    line-height: 1.2;
                    text-align: left;
                    padding: .55em .8em;
                    outline: none;
                    cursor: pointer;
                    transition: background-color var(--doorpi-shell-motion-feedback) ease, border-color var(--doorpi-shell-motion-feedback) ease;
                }
                #executionLockActions .lock-action:hover {
                    background: var(--doorpi-shell-focus-fill);
                    border-color: var(--doorpi-shell-muted);
                }
                #executionLockActions .lock-action:focus {
                    background: var(--doorpi-shell-focus-fill);
                    border-color: var(--doorpi-shell-focus);
                    box-shadow: inset 2px 0 var(--doorpi-shell-focus);
                }
                #executionLockActions .lock-action-label {
                    grid-column: -3 / -2;
                    grid-row: 1;
                    overflow-wrap: anywhere;
                }
                #executionLockActions .lock-action-icon {
                    grid-column: 1;
                    grid-row: 1;
                    width: .95em;
                    height: .95em;
                    background: var(--doorpi-shell-accent);
                    clip-path: polygon(20% 5%, 88% 50%, 20% 95%);
                }
                #executionLockActions #executionLockClose {
                    grid-template-columns: minmax(0, 1fr) auto;
                }
                #executionLockActions .gp-hint {
                    grid-column: -2 / -1;
                    grid-row: 1;
                    font-family: 'Segoe UI', system-ui, sans-serif;
                    margin: 0;
                    visibility: hidden;
                    transition: none;
                    background: transparent !important;
                    box-shadow: none !important;
                }
                #executionLockActions .lock-action:focus .gp-hint { visibility: visible; }
                @media (prefers-reduced-motion: reduce) {
                    #executionLockActions .lock-action { transition: none; }
                }
                #executionLockSessionPair {
                    display: none;
                    align-items: center;
                    justify-content: center;
                    gap: 10px;
                    width: 100%;
                    margin-top: 10px;
                    margin-bottom: 2px;
                    pointer-events: none;
                }
                #gameLaunchOverlay.execution-lock-visible.has-session-pair #executionLockSessionPair {
                    display: flex;
                }
                #executionLockSessionPair .pair-chip {
                    display: inline-flex;
                    align-items: center;
                    gap: 8px;
                    min-width: 138px;
                    max-width: 214px;
                    padding: 6px 9px;
                    border-radius: 10px;
                    border: 1px solid rgba(255,255,255,.16);
                    background: rgba(10,10,20,.50);
                }
                #executionLockSessionPair .pair-chip.store {
                    border-color: rgba(122, 184, 255, 0.42);
                    background: rgba(26, 56, 98, 0.28);
                }
                #executionLockSessionPair .pair-chip.game {
                    border-color: rgba(80, 255, 195, 0.34);
                    background: rgba(17, 64, 53, 0.24);
                }
                #executionLockSessionPair .pair-thumb {
                    width: 30px;
                    height: 42px;
                    border-radius: 7px;
                    background: #1b1f36;
                    background-size: cover;
                    background-position: center;
                    border: 1px solid rgba(255,255,255,.14);
                    flex: 0 0 auto;
                }
                #executionLockSessionPair .pair-meta {
                    min-width: 0;
                    display: flex;
                    flex-direction: column;
                    gap: 2px;
                }
                #executionLockSessionPair .pair-role {
                    font-size: .66rem;
                    font-weight: 600;
                    letter-spacing: .04em;
                    text-transform: uppercase;
                    color: rgba(255,255,255,.58);
                }
                #executionLockSessionPair .pair-name {
                    font-size: .78rem;
                    font-weight: 600;
                    color: rgba(255,255,255,.92);
                    white-space: nowrap;
                    overflow: hidden;
                    text-overflow: ellipsis;
                    max-width: 142px;
                }
`;
            document.head.appendChild(s);
        })();

        // --- Criação Dinâmica do botão de Cancelar ---
        let cancelBtn = document.getElementById('overlayCancelLaunchBtn');
        if (!cancelBtn) {
            cancelBtn = document.createElement('button');
            cancelBtn.id = 'overlayCancelLaunchBtn';
            cancelBtn.className = 'cancel-btn';
            cancelBtn.dataset.gamepadHint = 'confirm'; // Mapeia o ícone "Confirmar (A / Cross)" automaticamente
            cancelBtn.style.opacity = '0';
            cancelBtn.style.transition = 'opacity 0.4s ease';
            cancelBtn.style.display = 'none';
            cancelBtn.tabIndex = 0;

            cancelBtn.addEventListener('click', () => {
                postToHost({ action: 'cancelGameLaunch' });
            });

            const actionContainer = document.getElementById('launchActions') || statusEl?.parentElement;
            if (actionContainer) {
                actionContainer.appendChild(cancelBtn);
            }
        }

        let lockActions = document.getElementById('executionLockActions');
        if (!lockActions) {
            lockActions = document.createElement('div');
            lockActions.id = 'executionLockActions';
            lockActions.innerHTML = `
                <button id="executionLockRestore" class="lock-action" type="button" data-gamepad-hint="confirm">
                    <span class="lock-action-icon" aria-hidden="true"></span>
                    <span class="lock-action-label">${t('executionLockRestore')}</span>
                </button>
                <button id="executionLockClose" class="lock-action danger" type="button" data-gamepad-hint="confirm">
                    <span class="lock-action-label">${t('executionLockCloseProcess')}</span>
                </button>
            `;

            const consumeGpuUpdaterReturnClick = event => {
                const isGpuUpdaterLock = window._lastExecutionLockData?.kind === 'gpuUpdater';
                if (!isGpuUpdaterLock || !event.isTrusted ||
                    Date.now() >= (window._gpuUpdaterPointerGuardUntil || 0)) return false;

                event.preventDefault();
                event.stopImmediatePropagation();
                return true;
            };

            lockActions.querySelector('#executionLockRestore')?.addEventListener('click', event => {
                if (consumeGpuUpdaterReturnClick(event)) return;
                postToHost({ action: 'restoreExecutionLock' });
            });
            lockActions.querySelector('#executionLockClose')?.addEventListener('click', event => {
                if (consumeGpuUpdaterReturnClick(event)) return;
                postToHost({ action: 'closeExecutionLock' });
            });

            const cardContainer = overlay?.querySelector('.overlay-card');
            if (cardContainer) {
                cardContainer.appendChild(lockActions);
            }
        }

        let sessionPair = document.getElementById('executionLockSessionPair');
        if (!sessionPair) {
            sessionPair = document.createElement('div');
            sessionPair.id = 'executionLockSessionPair';
            const insertAnchor = nameEl?.nextElementSibling;
            if (nameEl?.parentElement) {
                if (insertAnchor) {
                    nameEl.parentElement.insertBefore(sessionPair, insertAnchor);
                } else {
                    nameEl.parentElement.appendChild(sessionPair);
                }
            }
        }

        function clearSessionPair() {
            overlay.classList.remove('has-session-pair');
            if (sessionPair) {
                sessionPair.innerHTML = '';
                sessionPair.style.display = 'none';
            }
        }

        function appendSessionChip(container, role, visual) {
            const chip = document.createElement('div');
            chip.className = `pair-chip ${role}`;

            const thumb = document.createElement('div');
            thumb.className = 'pair-thumb';
            if (visual?.image) {
                thumb.style.backgroundImage = `url('${visual.image}')`;
            }

            const meta = document.createElement('div');
            meta.className = 'pair-meta';

            const roleEl = document.createElement('div');
            roleEl.className = 'pair-role';
            roleEl.textContent = role === 'game' ? t('pairRoleGame') : t('pairRoleStore');

            const name = document.createElement('div');
            name.className = 'pair-name';
            name.textContent = visual?.name || (role === 'game' ? t('genericGameName') : t('genericStoreName'));

            meta.appendChild(roleEl);
            meta.appendChild(name);
            chip.appendChild(thumb);
            chip.appendChild(meta);
            container.appendChild(chip);
        }

        function renderSessionPair(data = {}) {
            if (!sessionPair) return;
            const pair = _executionStoreGameVisualPair(data);
            if (!pair) {
                clearSessionPair();
                return;
            }

            sessionPair.innerHTML = '';
            appendSessionChip(sessionPair, 'store', pair.store);
            appendSessionChip(sessionPair, 'game', pair.game);
            sessionPair.style.display = 'flex';
            overlay.classList.add('has-session-pair');
        }

        let executionLockFocusTimerA = 0;
        let executionLockFocusTimerB = 0;
        function clearExecutionLockFocusTimers() {
            if (executionLockFocusTimerA) clearTimeout(executionLockFocusTimerA);
            if (executionLockFocusTimerB) clearTimeout(executionLockFocusTimerB);
            executionLockFocusTimerA = 0;
            executionLockFocusTimerB = 0;
        }

        // Resolvido a partir de strings.js
        const getI18n = () => ({
            opening: t('launchOpening'),
            waiting: t('launchWaiting'),
            waitingGame: t('launchWaitingGame') || t('launchWaiting'),
            waitingStore: t('launchWaitingStore') || t('launchWaiting'),
            waitingApp: t('launchWaitingApp') || t('launchWaiting'),
            running: t('launchRunning'),
            errTitle: t('launchErrTitle'),
            errCrash: t('launchErrCrash'),
            errTimeout: t('launchErrTimeout'),
            errGeneric: t('launchErrGeneric'),
            cancel: t('launchCancelBtn'),
            returningStore: t('launchReturningStore') || t('launchWaitingStore') || t('launchWaiting'),
            closingStore: t('launchClosingStore') || t('launchWaitingStore') || t('launchWaiting'),
            closingGame: t('launchClosingGame') || t('launchWaitingGame') || t('launchWaiting'),
            kindGame: t('launchKindGame'),
            kindApp: t('launchKindApp'),
            kindStore: t('launchKindStore'),
        });

        function setLaunchContext(kind = 'game') {
            const text = getI18n();
            const normalizedKind = kind === 'store' ? 'store' : (kind === 'app' ? 'app' : 'game');
            overlay.dataset.launchKind = normalizedKind;
            if (contextEl) {
                contextEl.textContent = normalizedKind === 'store'
                    ? text.kindStore
                    : (normalizedKind === 'app' ? text.kindApp : text.kindGame);
            }
        }

        function getWaitingText(text, launchKind) {
            if (launchKind === 'store') return text.waitingStore;
            if (launchKind === 'app') return text.waitingApp;
            return text.waitingGame || text.waiting;
        }

        function setState(state) {
            overlay.classList.remove('state-loading', 'state-running', 'state-error');
            overlay.classList.add('state-' + state);
        }

        function setArt(gridImage) {
            artBox.innerHTML = '';
            if (gridImage) {
                const img = document.createElement('img');
                img.src = gridImage;
                img.alt = '';
                img.onerror = () => setArtFallback();
                artBox.appendChild(img);
            } else {
                setArtFallback();
            }
        }

        function invalidatePendingHideCleanup() {
            overlay._hideCleanupToken = Number(overlay._hideCleanupToken || 0) + 1;
        }

        function setArtFallback() {
            artBox.innerHTML = `
          <svg class="game-art-placeholder" viewBox="0 0 24 24" fill="none"
               xmlns="http://www.w3.org/2000/svg">
            <rect x="2" y="6" width="20" height="12" rx="3"
                  stroke="white" stroke-width="1.5"/>
            <path d="M7 12h4M9 10v4" stroke="white" stroke-width="1.5"
                  stroke-linecap="round"/>
            <circle cx="15" cy="12" r="0.75" fill="white"/>
            <circle cx="17" cy="10.5" r="0.75" fill="white"/>
            <circle cx="17" cy="13.5" r="0.75" fill="white"/>
          </svg>`;
        }

        function show(gameName, heroImage, gridImage, isRestore = false, launchKind = 'game') {
            invalidatePendingHideCleanup();
            const text = getI18n();
            const waitingText = getWaitingText(text, launchKind);
            nameEl.textContent = gameName || '';
            cancelBtn.innerHTML = `<span>${text.cancel}</span>`;

            // Nunca permitir mistura entre "aguardando janela" e "EM EXECUÇÃO".
            // Ao iniciar fluxo de launch/loading, sempre sai do modo execution-lock.
            hideExecutionLock();
            clearSessionPair();
            setLaunchContext(launchKind);

            if (bg) bg.style.backgroundImage = heroImage ? `url('${heroImage}')` : 'none';
            setArt(gridImage);
            setState('loading');

            overlay.style.pointerEvents = 'all';
            overlay.classList.add('visible');
            if (overlay._waitTimer) clearTimeout(overlay._waitTimer);

            if (isRestore) {
                statusEl.textContent = waitingText;
                cancelBtn.style.display = 'inline-flex';
                cancelBtn.style.opacity = '1';

                setTimeout(() => {
                    if (typeof updateGamepadUI === 'function') updateGamepadUI(isGamepadConnected, _controllerType);
                    cancelBtn.focus();
                }, 50);
            } else {
                // Fluxo normal (novo lançamento)
                statusEl.textContent = text.opening;
                cancelBtn.style.display = 'none';
                cancelBtn.style.opacity = '0';

                overlay._waitTimer = setTimeout(() => {
                    if (overlay.classList.contains('state-loading')) {
                        statusEl.textContent = waitingText;
                        cancelBtn.style.display = 'inline-flex';
                        setTimeout(() => {
                            cancelBtn.style.opacity = '1';
                            if (typeof updateGamepadUI === 'function') updateGamepadUI(isGamepadConnected, _controllerType);
                            cancelBtn.focus();
                        }, 50);
                    }
                }, 3500);
            }
        }

        function showStoreTransition(data = {}) {
            invalidatePendingHideCleanup();
            const text = getI18n();
            const mode = data.mode || 'returning';
            nameEl.textContent = data.name || '';

            hideExecutionLock();
            clearSessionPair();
            setLaunchContext('store');
            if (overlay._waitTimer) clearTimeout(overlay._waitTimer);

            if (bg) bg.style.backgroundImage = data.heroImage ? `url('${data.heroImage}')` : 'none';
            setArt(data.gridImage || '');
            setState('loading');

            statusEl.textContent = mode === 'closing' ? text.closingStore : text.returningStore;
            cancelBtn.style.display = 'none';
            cancelBtn.style.opacity = '0';
            overlay.style.pointerEvents = 'all';
            overlay.classList.add('visible', 'store-transition-visible');
        }

        function showGpuRestarting(data = {}) {
            invalidatePendingHideCleanup();
            if (overlay._waitTimer) {
                clearTimeout(overlay._waitTimer);
                overlay._waitTimer = 0;
            }
            clearExecutionLockFocusTimers();
            clearSessionPair();
            setLaunchContext('app');
            overlay.classList.remove('execution-lock-visible', 'store-transition-visible', 'store-install-lock');
            overlay.dataset.executionLockKey = '';

            nameEl.textContent = data.name || '';
            statusEl.textContent = t('gpuUpdaterRestarting');
            if (bg) bg.style.backgroundImage = data.imageUrl ? `url('${data.imageUrl}')` : 'none';
            setArt(data.imageUrl || '');
            setState('loading');

            cancelBtn.style.display = 'none';
            cancelBtn.style.opacity = '0';
            overlay.style.pointerEvents = 'all';
            overlay.style.zIndex = '30000';
            overlay.classList.add('visible');
        }

        function setRunning(message = '') {
            const text = getI18n();
            const el = document.getElementById('overlayRunningText');
            if (el) el.textContent = message || text.running;


            const cancelBtn = document.getElementById('overlayCancelLaunchBtn');
            if (cancelBtn) {
                cancelBtn.style.opacity = '0';
                setTimeout(() => { cancelBtn.style.display = 'none'; }, 300);
            }

            setState('running');
        }

        function setLaunchStatus(stage, message) {
            if (!overlay.classList.contains('visible')) return;
            if (overlay._waitTimer) {
                clearTimeout(overlay._waitTimer);
                overlay._waitTimer = 0;
            }

            if (stage === 'running') {
                setRunning(message);
                return;
            }

            setState('loading');
            statusEl.textContent = message || (stage === 'findingWindow' ? 'Procurando janela...' : getI18n().opening);
            cancelBtn.style.display = 'none';
            cancelBtn.style.opacity = '0';
        }

        function setError(gameName, reason) {
            invalidatePendingHideCleanup();
            const text = getI18n();
            if (overlay._waitTimer) clearTimeout(overlay._waitTimer);
            cancelBtn.style.display = 'none';
            overlay.classList.remove('execution-lock-visible');
            overlay.style.zIndex = '';
            clearSessionPair();

            errTitle.textContent = text.errTitle + (gameName ? ` "${gameName}"` : '');
            errSub.textContent = reason === 'crash' ? text.errCrash
                : reason === 'timeout' ? text.errTimeout
                    : text.errGeneric;
            setState('error');
            setTimeout(() => document.getElementById('overlayDismissBtn')?.focus(), 50);
        }

        function showExecutionLock(data = {}) {
            invalidatePendingHideCleanup();
            if (overlay._waitTimer) clearTimeout(overlay._waitTimer);
            const hasActionableTarget = !!(data.id || data.url);
            if (!hasActionableTarget) {
                return;
            }
            const fallbackName =
                data.kind === 'game' || data.channel === 'games' ? t('runningGameName') :
                    data.kind === 'storeInstall' || data.appType === 'storeInstall' ? t('storeInstallRunning') :
                    data.kind === 'store' || data.channel === 'stores' ? t('runningStoreName') :
                        t('runningSessionName');
            const name = data.name || data.gameName || fallbackName;
            const hasContext = name || data.id || data.url;
            if (!hasContext || Date.now() < (window._doorpiOfficialReturnSuppressUntil || 0)) {
                hide();
                return;
            }

            const isStoreInstallLock = data.kind === 'storeInstall' || data.appType === 'storeInstall';
            const isGpuUpdaterLock = data.kind === 'gpuUpdater' || data.appType === 'gpuUpdater';
            const executionKind = isStoreInstallLock || data.kind === 'store' || data.channel === 'stores'
                ? 'store'
                : (data.kind === 'game' || data.channel === 'games' ? 'game' : 'app');
            setLaunchContext(executionKind);
            const nextContextKey = `${data.kind || ''}|${data.channel || ''}|${data.id || ''}|${data.url || ''}`;
            const currentContextKey = overlay.dataset.executionLockKey || '';
            const isAlreadyVisible =
                overlay.classList.contains('visible') &&
                overlay.classList.contains('execution-lock-visible');
            const isSameContextVisible = isAlreadyVisible && currentContextKey === nextContextKey;
            const shouldPreserveFocus = isSameContextVisible;
            overlay.dataset.executionLockKey = nextContextKey;

            nameEl.textContent = name;
            statusEl.textContent = t('executionLockStatusRunning');
            overlay.classList.toggle('store-install-lock', isStoreInstallLock);
            overlay.classList.toggle('gpu-updater-lock', isGpuUpdaterLock);
            const closeAction = lockActions.querySelector('#executionLockClose .lock-action-label');
            if (closeAction) {
                closeAction.textContent = isStoreInstallLock
                    ? t('executionLockCancelInstall')
                    : t('executionLockCloseProcess');
            }
            const restoreAction = lockActions.querySelector('#executionLockRestore .lock-action-label');
            if (restoreAction) {
                restoreAction.textContent = isStoreInstallLock
                    ? t('executionLockReturnInstall')
                    : t('executionLockRestore');
            }
            if (bg && (data.heroImage || !isSameContextVisible)) {
                bg.style.backgroundImage = data.heroImage ? `url('${data.heroImage}')` : 'none';
            }
            if (data.gridImage || !isSameContextVisible) {
                setArt(data.gridImage);
            }
            setState('running');
            renderSessionPair(data);

            cancelBtn.style.display = 'none';
            cancelBtn.style.opacity = '0';
            overlay.style.pointerEvents = 'all';
            overlay.style.zIndex = '30000';
            overlay.classList.add('visible', 'execution-lock-visible');

            const focusPrimary = () => {
                const primary = document.getElementById('executionLockRestore');
                if (primary && primary.offsetWidth > 0 && primary.offsetHeight > 0) primary.focus();
            };
            const lockHasFocus = !!(lockActions && lockActions.contains(document.activeElement));
            clearExecutionLockFocusTimers();
            executionLockFocusTimerA = setTimeout(() => {
                if (typeof updateGamepadUI === 'function') updateGamepadUI(isGamepadConnected, _controllerType);
                if (!shouldPreserveFocus || !lockHasFocus) focusPrimary();
            }, 50);
            executionLockFocusTimerB = setTimeout(() => {
                if (!shouldPreserveFocus || !lockHasFocus) focusPrimary();
            }, 220);
        }

        function focusExecutionLockActions() {
            if (!overlay.classList.contains('visible') ||
                !overlay.classList.contains('execution-lock-visible')) return false;

            clearExecutionLockFocusTimers();
            const primary = document.getElementById('executionLockRestore');
            if (!primary || primary.offsetWidth <= 0 || primary.offsetHeight <= 0) return false;
            requestAnimationFrame(() => requestAnimationFrame(() => primary.focus()));
            return true;
        }

        function hideExecutionLock() {
            clearExecutionLockFocusTimers();
            overlay.classList.remove('execution-lock-visible');
            overlay.style.zIndex = '';
            overlay.classList.remove('store-install-lock');
            overlay.classList.remove('gpu-updater-lock');
            overlay.dataset.executionLockKey = '';
            clearSessionPair();
            lockActions?.querySelectorAll('button').forEach(btn => {
                if (document.activeElement === btn) btn.blur();
            });
        }

        function showGameClosing(data = {}) {
            invalidatePendingHideCleanup();
            if (overlay._waitTimer) {
                clearTimeout(overlay._waitTimer);
                overlay._waitTimer = 0;
            }
            hideExecutionLock();
            clearSessionPair();
            setLaunchContext('game');
            nameEl.textContent = data.gameName || t('runningGameName');
            statusEl.textContent = getI18n().closingGame;
            if (bg) bg.style.backgroundImage = data.heroImage ? `url('${data.heroImage}')` : 'none';
            setArt(data.gridImage || data.staticVertical || data.vertical || '');
            setState('loading');
            overlay.classList.remove('store-transition-visible', 'store-install-lock', 'gpu-updater-lock');
            overlay.dataset.executionLockKey = '';
            cancelBtn.style.display = 'none';
            cancelBtn.style.opacity = '0';
            overlay.style.pointerEvents = 'all';
            overlay.style.zIndex = '30000';
            overlay.classList.add('visible', 'doorpi-game-closing');
        }

        function hide() {
            const cleanupToken = Number(overlay._hideCleanupToken || 0) + 1;
            overlay._hideCleanupToken = cleanupToken;
            if (overlay._waitTimer) clearTimeout(overlay._waitTimer);
            clearExecutionLockFocusTimers();
            cancelBtn.style.opacity = '0';
            overlay.classList.remove('execution-lock-visible', 'store-transition-visible', 'doorpi-game-closing');
            overlay.style.zIndex = '';
            overlay.classList.remove('store-install-lock');
            overlay.classList.remove('gpu-updater-lock');
            overlay.dataset.executionLockKey = '';
            clearSessionPair();


            setTimeout(() => {
                if (overlay._hideCleanupToken !== cleanupToken) return;
                cancelBtn.style.display = 'none';
                if (document.activeElement === cancelBtn) {
                    cancelBtn.blur();
                }
            }, 300);

            overlay.style.pointerEvents = 'none';
            overlay.style.backdropFilter = 'none';
            overlay.style.webkitBackdropFilter = 'none';
            overlay.classList.remove('visible');

            setTimeout(() => {
                if (overlay._hideCleanupToken !== cleanupToken || overlay.classList.contains('visible')) return;
                overlay.style.backdropFilter = '';
                overlay.style.webkitBackdropFilter = '';
                setState('loading');
                nameEl.textContent = '';
                setArtFallback();
                if (bg) bg.style.backgroundImage = 'none';
            }, 400);
        }

        return { show, showStoreTransition, showGpuRestarting, setRunning, setLaunchStatus, setError, hide, showExecutionLock, showGameClosing, focusExecutionLockActions, hideExecutionLock };
    })();


    // Announce the installed input/bridge handlers independently of ExecuteScript
    // health probes, whose reply can time out during debugger startup.
    const announceFrontendReady = () => requestAnimationFrame(() => requestAnimationFrame(() => {
        postToHost({ action: 'doorpiFrontendReady' });
    }));
    if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', announceFrontendReady, { once:true });
    else announceFrontendReady();

    let _extensionUpdateTimer = 0;
    let _extensionUpdatesRequested = false;
    window.scheduleDoorpiExtensionUpdateCheck = () => {
        if (_extensionUpdatesRequested || _extensionUpdateTimer || !window._doorpiUserSessionReady) return;
        const profileId = String(window._doorpiCurrentUserId || '');
        _extensionUpdateTimer = setTimeout(() => {
            _extensionUpdateTimer = 0;
            if (!window._doorpiUserSessionReady || profileId !== String(window._doorpiCurrentUserId || '')) {
                window.scheduleDoorpiExtensionUpdateCheck();
                return;
            }
            _extensionUpdatesRequested = true;
            postToHost({ action: 'requestExtensionUpdates' });
        }, 1500);
    };
