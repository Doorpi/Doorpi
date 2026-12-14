// =============================================================================
// renderer.js — Renderização Blindada contra Stuttering (Off-DOM Preloading)
// =============================================================================

// =============================================================================
// renderer.js — CardInteraction Definitivo (Decode via GPU Off-Thread)
// =============================================================================

function _doorpiFeaturedCardSrc(card) {
    return card?.dataset?.staticVertical
        || card?.dataset?.vertical
        || card?.dataset?.staticHorizontal
        || card?.dataset?.horizontal
        || '';
}

function _doorpiRestingCardSrc(card) {
    const canUseLiveAsStatic = card?.dataset?.isAnimated !== 'true';
    return card?.dataset?.staticVertical
        || (canUseLiveAsStatic ? card?.dataset?.vertical : '')
        || '';
}

let _doorpiFeatureArtRequest = 0;
let _doorpiFeatureBannerRequest = 0;
let _doorpiFeatureLogoRequest = 0;

window.clearHomeFeatureLogo = function () {
    ++_doorpiFeatureLogoRequest;
    const logo = document.getElementById('gameLogo');
    if (logo) {
        logo.classList.remove('visible');
        logo.removeAttribute('src');
        delete logo.dataset.owner;
    }
    document.getElementById('homeFeatureStage')?.classList.remove('has-logo');
};

function _doorpiSetFeatureLogo(logo, stage, card, source) {
    const request = ++_doorpiFeatureLogoRequest;
    const identity = `${card.dataset.channel || 'games'}:${stage.dataset.cardId}`;
    const profile = window._doorpiCurrentUserId;
    const current = () => request === _doorpiFeatureLogoRequest &&
        profile === window._doorpiCurrentUserId && logo.dataset.owner === identity;
    if (logo.dataset.owner !== identity || !source) {
        logo.classList.remove('visible');
        logo.removeAttribute('src');
        stage.classList.remove('has-logo');
    }
    logo.dataset.owner = identity;
    logo.onload = null;
    logo.onerror = null;
    if (!source) return;
    const reveal = src => {
        if (!current()) return;
        if (logo.getAttribute('src') !== src) logo.src = src;
        logo.classList.add('visible');
        stage.classList.add('has-logo');
    };
    if (logo.getAttribute('src') === source && logo.complete && logo.naturalWidth > 0) {
        reveal(source);
        return;
    }
    // Keep the current image while its animated version loads. Never let a failed
    // animated asset (or a response for another selection) erase a working logo.
    const load = (src, fallback) => {
        const image = new Image();
        image.onload = () => reveal(src);
        image.onerror = () => {
            if (!current()) return;
            if (fallback && fallback !== src) { load(fallback, ''); return; }
            if (!logo.getAttribute('src')) stage.classList.remove('has-logo');
        };
        image.src = src;
    };
    load(source, card.dataset.staticLogo || '');
}

function _doorpiHomeChannelLabel(channel) {
    if (channel === 'media') return typeof t === 'function' ? t('homeAppsEyebrow') : 'Aplicativo selecionado';
    if (channel === 'stores') return typeof t === 'function' ? t('homeStoresEyebrow') : 'Loja selecionada';
    return typeof t === 'function' ? t('homeGamesEyebrow') : 'Jogo selecionado';
}

function _doorpiHomeSourceLabel(card) {
    const source = String(card?.dataset?.source || card?.dataset?.appType || '').trim();
    const channel = String(card?.dataset?.channel || '').toLowerCase();
    const appType = String(card?.dataset?.appType || '').toLowerCase();
    const emulatorId = String(card?.dataset?.emulatorId || '').trim();
    const emulatorName = String(card?.dataset?.emulatorName || '').trim();
    const appId = String(card?.dataset?.id || card?.dataset?.appId || '').toLowerCase();
    const streamingAppIds = new Set([
        'youtube', 'netflix', 'twitch', 'kick', 'disneyplus',
        'primevideo', 'appletv', 'max', 'crunchyroll'
    ]);

    if (channel === 'games' && emulatorId) {
        if (emulatorName) return emulatorName;
        return emulatorId.split(/[-_\s]+/).filter(Boolean)
            .map(part => part.length <= 4
                ? part.toUpperCase()
                : part.charAt(0).toUpperCase() + part.slice(1))
            .join(' ') || (typeof t === 'function' ? t('platformLabels.Emulador') : 'Emulador');
    }

    if (channel === 'media') {
        if (streamingAppIds.has(appId))
            return typeof t === 'function' ? t('homeSourceStreaming') : 'Streaming';
        if (appType === 'exe')
            return typeof t === 'function' ? t('homeSourceApplication') : 'Aplicativo';
        if (appType === 'browser' || appType === 'webview')
            return typeof t === 'function' ? t('homeSourceWebApp') : 'Aplicativo web';
    }

    const known = {
        steam: 'Steam',
        epic: 'Epic Games',
        gog: 'GOG',
        windows: 'Windows',
        folder: 'Windows',
        emulator: 'Emulador',
        web: typeof t === 'function' ? t('homeSourceWebApp') : 'Aplicativo web',
        browser: typeof t === 'function' ? t('homeSourceWebApp') : 'Aplicativo web',
        webview: typeof t === 'function' ? t('homeSourceWebApp') : 'Aplicativo web',
        exe: typeof t === 'function' ? t('homeSourceApplication') : 'Aplicativo',
        store: typeof t === 'function' ? t('homeSourceStore') : 'Loja'
    };
    return known[source.toLowerCase()] || source;
}

function _doorpiSetFeatureArt(target, src) {
    const stage = document.getElementById('homeFeatureStage');
    const requestId = ++_doorpiFeatureArtRequest;
    if (!target || !stage) return;

    if (!src) {
        target.removeAttribute('src');
        stage.classList.remove('has-art');
        return;
    }

    const current = target.getAttribute('src') || '';
    if (current === src || target.src?.endsWith(src)) {
        stage.classList.add('has-art');
        return;
    }

    stage.classList.add('is-changing');
    const preload = new Image();
    preload.onload = () => {
        if (requestId !== _doorpiFeatureArtRequest) return;
        target.src = src;
        stage.classList.add('has-art');
        requestAnimationFrame(() => stage.classList.remove('is-changing'));
    };
    preload.onerror = () => {
        if (requestId !== _doorpiFeatureArtRequest) return;
        target.removeAttribute('src');
        stage.classList.remove('has-art', 'is-changing');
    };
    preload.src = src;
}

function _doorpiSetFeatureBanner(target, src) {
    const stage = document.getElementById('homeFeatureStage');
    const requestId = ++_doorpiFeatureBannerRequest;
    if (!target || !stage) return;

    if (!src) {
        target.removeAttribute('src');
        stage.classList.remove('has-scene-art');
        return;
    }

    const current = target.getAttribute('src') || '';
    if (current === src || target.src?.endsWith(src)) {
        stage.classList.add('has-scene-art');
        return;
    }

    stage.classList.remove('has-scene-art');
    const preload = new Image();
    preload.onload = () => {
        if (requestId !== _doorpiFeatureBannerRequest) return;
        target.src = src;
        requestAnimationFrame(() => stage.classList.add('has-scene-art'));
    };
    preload.onerror = () => {
        if (requestId !== _doorpiFeatureBannerRequest) return;
        target.removeAttribute('src');
        stage.classList.remove('has-scene-art');
    };
    preload.src = src;
}

function _doorpiFormatMinutes(value) {
    const minutes = Math.max(0, Math.round(Number(value) || 0));
    if (!minutes) return '';
    const hours = Math.floor(minutes / 60);
    const rest = minutes % 60;
    if (!hours) return `${rest}min`;
    if (!rest) return `${hours}h`;
    return `${hours}h ${rest}min`;
}

function _doorpiRenderFeatureRuntime(card, stage, meta, action) {
    if (!card || !stage || !meta || !action) return;

    const channel = card.dataset.channel || 'games';
    const isRunning = card.classList.contains('is-running');
    const isNew = card.classList.contains('new-game');
    const isLocked = card.classList.contains('admin-locked');
    const source = _doorpiHomeSourceLabel(card);

    stage.classList.toggle('is-running', isRunning);
    action.textContent = isRunning
        ? (typeof t === 'function' ? t('resumeLabel') : 'Retomar')
        : (typeof t === 'function'
            ? t(channel === 'games' ? 'homePlayAction' : 'homeOpenAction')
            : (channel === 'games' ? 'Jogar' : 'Abrir'));

    meta.replaceChildren();
    [
        { value: source, className: 'is-source' },
        {
            value: isRunning ? (typeof t === 'function' ? t('runningLabel') : 'Em execução') : '',
            className: 'is-runtime'
        },
        { value: isNew ? (typeof t === 'function' ? t('badgeNew') : 'Novo') : '', className: 'is-new' },
        { value: isLocked ? 'Bloqueado' : '', className: 'is-locked' }
    ].filter(entry => entry.value).forEach(entry => {
        const chip = document.createElement('span');
        chip.className = entry.className;
        chip.textContent = entry.value;
        meta.appendChild(chip);
    });
}

window.updateHomeFeatureRuntimeState = function (card) {
    const stage = document.getElementById('homeFeatureStage');
    const meta = document.getElementById('homeFeatureMeta');
    const action = document.getElementById('homeFeatureActionLabel');
    if (!card || !stage || !meta || !action) return;

    const cardId = card.dataset.id || card.dataset.gameId || card.dataset.appId || '';
    if (!cardId || stage.dataset.cardId !== cardId) return;
    _doorpiRenderFeatureRuntime(card, stage, meta, action);
};

window.updateHomeFeatureActionAvailability = function () {
    const stage = document.getElementById('homeFeatureStage');
    if (!stage) return;
    const card = document.activeElement?.closest?.('#gameGrid .card, #mediaGrid .card, #storesGrid .card');
    const id = card?.dataset.id || card?.dataset.gameId || card?.dataset.appId || '';
    stage.classList.toggle('has-card-focus', !!id && id === stage.dataset.cardId &&
        !card.classList.contains('add-card') && !card.classList.contains('loading-card'));
};
document.addEventListener('focusin', () => window.updateHomeFeatureActionAvailability());
document.addEventListener('focusout', () => queueMicrotask(() => window.updateHomeFeatureActionAvailability()));

const homeTrophies = (() => {
    let profileId = '';
    let requestId = 0;
    let refreshTimer;
    let featuredCard = null;
    let byApp = new Map();
    let aliases = new Map();

    function render() {
        const indicator = document.getElementById('homeFeatureTrophies');
        if (!indicator) return;
        const data = featuredCard?.isConnected ? featuredCard.dataset : null;
        const steamId = Number(/^steam:\/\/(?:rungameid|run)\/(\d+)(?:\/|$)/i.exec(data?.launchUrl || '')?.[1]);
        const appId = steamId || aliases.get((data?.id || '').toLowerCase()) ||
            aliases.get((data?.path || '').toLowerCase());
        const progress = data && (data.channel || 'games') === 'games' && profileId ? byApp.get(appId) : null;
        const icon = progress && window.doorpiTrophyIcon?.(progress.earned === progress.total ? 'platinum' : 'cup');
        if (!icon) {
            indicator.hidden = true;
            return;
        }

        indicator.innerHTML = icon;
        indicator.append(`${progress.earned}/${progress.total}`);
        const label = typeof t === 'function'
            ? t('steam.progress', progress.earned, progress.total)
            : `${progress.earned}/${progress.total}`;
        const title = progress.earned === progress.total && typeof t === 'function'
            ? `${t('steam.platinumTitle')} · ${label}` : label;
        indicator.title = title;
        indicator.setAttribute('role', 'img');
        indicator.setAttribute('aria-label', title);
        indicator.hidden = false;
    }

    function refresh() {
        clearTimeout(refreshTimer);
        const id = ++requestId;
        if (!profileId) return;
        refreshTimer = setTimeout(() => postToHost({
            action: 'homeTrophyProgress', profileId, requestId: id
        }), 120);
    }

    return {
        setProfile(id) {
            if ((id || '').toLowerCase() === profileId.toLowerCase()) return;
            profileId = id || '';
            byApp.clear();
            aliases.clear();
            render();
            refresh();
        },
        onProgress(message) {
            if (message.requestId !== requestId || message.profileId.toLowerCase() !== profileId.toLowerCase()) return;
            byApp = new Map(message.progress.map(game => [game.appId, game]));
            aliases = new Map(Object.entries(message.libraryAliases).map(([key, appId]) => [key.toLowerCase(), appId]));
            render();
        },
        onChange(id) {
            if (profileId && id?.toLowerCase() === profileId.toLowerCase()) refresh();
        },
        setCard(card) {
            featuredCard = card;
            render();
        }
    };
})();
window.DoorpiHomeTrophies = homeTrophies;

window.updateHomeFeatureStage = function (card, options = {}) {
    if (!card || card.classList.contains('add-card') || card.classList.contains('loading-card')) return;

    const stage = document.getElementById('homeFeatureStage');
    const art = document.getElementById('homeFeatureArt');
    const banner = document.getElementById('homeFeatureBanner');
    const logo = document.getElementById('gameLogo');
    const title = document.getElementById('homeFeatureTitle');
    const eyebrow = document.getElementById('homeFeatureEyebrow');
    const meta = document.getElementById('homeFeatureMeta');
    const action = document.getElementById('homeFeatureActionLabel');
    const playtime = document.getElementById('homeFeaturePlaytime');
    const playtimeValue = document.getElementById('homeFeaturePlaytimeValue');
    if (!stage || !art || !logo || !title || !eyebrow || !meta || !action) return;

    const channel = card.dataset.channel || 'games';
    const name = card.querySelector('.title')?.textContent?.trim() || card.dataset.name || '';
    // O card vertical é o único gatilho. Depois do pequeno atraso controlado por
    // CardInteraction, todas as artes podem trocar juntas para sua versão animada.
    const animateArtwork = options.animate === true;
    const horizontalArt = animateArtwork
        ? (card.dataset.horizontal || card.dataset.staticHorizontal || '')
        : (card.dataset.staticHorizontal || card.dataset.horizontal || '');
    const heroArt = animateArtwork
        ? (card.dataset.hero || card.dataset.staticHero || '')
        : (card.dataset.staticHero || card.dataset.hero || '');
    const artSrc = horizontalArt
        || card.dataset.staticVertical || card.dataset.vertical
        || heroArt || '';
    const bannerSrc = heroArt || horizontalArt || '';
    const logoSrc = animateArtwork
        ? (card.dataset.logo || card.dataset.staticLogo || '')
        : (card.dataset.staticLogo || card.dataset.logo || '');
    stage.dataset.channel = channel;
    stage.dataset.cardId = card.dataset.id || card.dataset.gameId || card.dataset.appId || '';
    stage.classList.toggle('uses-contained-art', !horizontalArt && !!artSrc);
    _doorpiSetFeatureArt(art, artSrc);
    _doorpiSetFeatureBanner(banner, bannerSrc);

    _doorpiSetFeatureLogo(logo, stage, card, logoSrc);

    title.textContent = name;
    eyebrow.textContent = _doorpiHomeChannelLabel(channel);
    _doorpiRenderFeatureRuntime(card, stage, meta, action);

    const totalPlaytime = _doorpiFormatMinutes(card.dataset.totalPlaytimeMinutes);
    const showPlaytime = channel === 'games';
    if (playtime && playtimeValue) {
        playtime.hidden = !showPlaytime;
        playtimeValue.textContent = totalPlaytime ||
            (typeof t === 'function' ? t('homeNotPlayedYet') : 'Ainda não jogado');
    }
    homeTrophies.setCard(channel === 'games' ? card : null);

    window.updateHomeFeatureActionAvailability();
};

function _doorpiSetCardImage(card, src) {
    const img = card?.querySelector?.('img');
    if (!img || !src) return;

    const currentAttr = img.getAttribute('src') || '';
    const currentSrc = img.src || '';
    if (currentAttr === src || currentSrc.endsWith(src)) return;

    img.style.display = '';
    img.src = src;
}

function _doorpiSyncFeaturedCardArt(root = document) {
    const grids = root?.matches?.('#gameGrid, #mediaGrid')
        ? [root]
        : Array.from(root?.querySelectorAll?.('#gameGrid, #mediaGrid') || []);

    grids.forEach(grid => {
        grid.querySelectorAll('.card:not(.add-card):not(.loading-card)').forEach(card => {
            const src = card.classList.contains('featured')
                ? _doorpiFeaturedCardSrc(card)
                : _doorpiRestingCardSrc(card);
            _doorpiSetCardImage(card, src);
        });
    });
}

window.syncFeaturedCardArt = _doorpiSyncFeaturedCardArt;

const CardInteraction = (() => {
    let heroTimer = null;
    let animTimer = null;
    let trailerTimer = null;
    let trailerExitTimer = null;
    let currentActiveCard = null;
    let preparedTrailerCard = null;
    let trailerPlayRequested = false;
    let youtubePlayer = null;
    let youtubeApiPromise = null;
    let trailerOwnsAudio = false;
    let trailerVolumeTimer = null;
    let youtubeRevealTimer = null;
    let fullscreenHintTimer = null;
    let fullscreenHintShown = false;
    const cinemaConsumedKeys = new Set();
    const cinemaDirectionByKey = Object.freeze({
        ArrowLeft: 'LEFT',
        ArrowRight: 'RIGHT',
        ArrowUp: 'UP',
        ArrowDown: 'DOWN'
    });
    let youtubePlaybackStartedAt = 0;
    let youtubeCleanerReady = false;

    const DEFAULT_TRAILER_VOLUME = 34;
    const TRAILER_VOLUME_FADE_MS = 1400;
    const TRAILER_START_DELAY_MS = 4500;
    const TRAILER_EXIT_FADE_MS = 580;
    const FULLSCREEN_HINT_DURATION_MS = 4000;
    function hideTrailerFullscreenHint() {
        if (fullscreenHintTimer !== null) clearTimeout(fullscreenHintTimer);
        fullscreenHintTimer = null;
        document.getElementById('homeTrailerFullscreenHint')?.setAttribute('aria-hidden', 'true');
    }

    function showTrailerFullscreenHint() {
        hideTrailerFullscreenHint();
        if (!document.body.classList.contains('home-trailer-playing')) return;
        document.getElementById('homeTrailerFullscreenHint')?.setAttribute('aria-hidden', 'false');
        fullscreenHintTimer = setTimeout(hideTrailerFullscreenHint, FULLSCREEN_HINT_DURATION_MS);
    }

    function syncTrailerFullscreenHint() {
        const fullscreen = document.body.classList.contains('home-trailer-cinema');
        document.body.classList.toggle('home-trailer-fullscreen-disabled', !fullscreen);
        const hint = document.getElementById('homeTrailerFullscreenHint');
        const label = document.getElementById('homeTrailerFullscreenHintLabel');
        if (!hint || !label) return;
        const key = fullscreen
            ? 'homeTrailerDisableFullscreen'
            : 'homeTrailerEnableFullscreen';
        label.dataset.i18n = key;
        label.textContent = typeof t === 'function' ? t(key) :
            (fullscreen ? 'Sair da tela cheia' : 'Ver em tela cheia');
        if (!document.body.classList.contains('home-trailer-playing')) hideTrailerFullscreenHint();
    }

    function toggleTrailerFullscreen() {
        if (!document.body.classList.contains('home-trailer-playing')) return false;
        // Fullscreen is a transient, explicit action. No idle timer or saved auto-entry preference.
        document.body.classList.toggle('home-trailer-cinema');
        syncTrailerFullscreenHint();
        showTrailerFullscreenHint();
        return true;
    }

    window.toggleHomeTrailerFullscreen = toggleTrailerFullscreen;
    syncTrailerFullscreenHint();

    function trailerTargetVolume() {
        const configured = Number(window.DoorpiSoundSettings?.getInternalVolumes?.().trailer);
        return Number.isFinite(configured)
            ? Math.max(0, Math.min(100, configured))
            : DEFAULT_TRAILER_VOLUME;
    }

    window.addEventListener('message', event => {
        const frame = document.querySelector('#homeFeatureTrailerEmbed iframe');
        if (!frame || event.source !== frame.contentWindow) return;

        if (event.data?.type === 'doorpiTrailerCleanerReady') {
            youtubeCleanerReady = true;
            if (youtubePlayer && trailerPlayRequested &&
                youtubePlayer.getPlayerState?.() === window.YT?.PlayerState?.PLAYING) {
                scheduleYoutubeReveal(currentActiveCard, youtubePlayer);
            }
            return;
        }

    });

    function applyTrailerAspect(value) {
        const ratio = Number(value);
        if (!Number.isFinite(ratio) || ratio <= 0) return;
        const backdrop = document.getElementById('homeTrailerBackdrop');
        if (!backdrop) return;
        const isNarrow = ratio < 1.55;
        backdrop.style.setProperty('--home-trailer-aspect', String(ratio));
        backdrop.classList.toggle('is-narrow-video', isNarrow);
    }

    function resetTrailerAspect() {
        const backdrop = document.getElementById('homeTrailerBackdrop');
        backdrop?.classList.remove('is-narrow-video');
        backdrop?.style.removeProperty('--home-trailer-aspect');
    }

    function clearTrailerMediaTimers() {
        if (trailerVolumeTimer) {
            clearInterval(trailerVolumeTimer);
            trailerVolumeTimer = null;
        }
        if (youtubeRevealTimer) {
            clearTimeout(youtubeRevealTimer);
            youtubeRevealTimer = null;
        }
        youtubePlaybackStartedAt = 0;
    }

    function leaveTrailerCinemaMode() {
        document.body.classList.remove('home-trailer-cinema');
        syncTrailerFullscreenHint();
    }

    function consumeCinemaWakeInput(event) {
        if (!event) return;
        if (event.cancelable) event.preventDefault();
        event.stopImmediatePropagation?.();
        event.stopPropagation?.();
    }

    function registerTrailerInteraction(event) {
        if (!document.body.classList.contains('home-trailer-playing')) return;
        const keyId = event?.type === 'keydown' ? (event.code || event.key || '') : '';
        if (event?.type === 'keydown' &&
            (keyId === 'KeyY' || event.key === 'y' || event.key === 'Y') &&
            toggleTrailerFullscreen()) {
            consumeCinemaWakeInput(event);
            return;
        }
        if (keyId && cinemaConsumedKeys.has(keyId)) {
            consumeCinemaWakeInput(event);
            return;
        }

        const wasCinemaActive = document.body.classList.contains('home-trailer-cinema');
        leaveTrailerCinemaMode();
        if (!wasCinemaActive) return;

        if (keyId) cinemaConsumedKeys.add(keyId);
        consumeCinemaWakeInput(event);
    }

    function fadeTrailerVolume(setVolume, target = trailerTargetVolume(), duration = TRAILER_VOLUME_FADE_MS) {
        if (trailerVolumeTimer) clearInterval(trailerVolumeTimer);
        const startedAt = performance.now();
        setVolume(0);
        trailerVolumeTimer = setInterval(() => {
            const progress = Math.min(1, (performance.now() - startedAt) / duration);
            const eased = 1 - Math.pow(1 - progress, 3);
            setVolume(target * eased);
            if (progress >= 1) {
                clearInterval(trailerVolumeTimer);
                trailerVolumeTimer = null;
            }
        }, 50);
    }

    function restoreDoorpiAudio() {
        if (!trailerOwnsAudio) return;
        trailerOwnsAudio = false;
        if (!window._isExternalAppRunning && document.hasFocus()) window._startSystemAudio?.(true);
    }

    function syncTrailerAudioOwnership(volume = trailerTargetVolume()) {
        const trailerIsVisible = document.body.classList.contains('home-trailer-playing');
        if (!trailerIsVisible || volume <= 0) {
            restoreDoorpiAudio();
            return;
        }

        if (trailerOwnsAudio) return;
        trailerOwnsAudio = true;
        if (window._audioPlayer?.pause) window._audioPlayer.pause(180);
        else window._stopSystemAudio?.();
    }

    function resetYoutubeHost() {
        const backdrop = document.getElementById('homeTrailerBackdrop');
        let host = document.getElementById('homeFeatureTrailerEmbed');
        if (host?.tagName === 'DIV') {
            host.replaceChildren();
            host.className = 'home-trailer-media home-trailer-embed';
            return host;
        }
        host?.remove();
        host = document.createElement('div');
        host.id = 'homeFeatureTrailerEmbed';
        host.className = 'home-trailer-media home-trailer-embed';
        backdrop?.appendChild(host);
        return host;
    }

    function disposeTrailerMedia(options = {}) {
        const video = document.getElementById('homeFeatureTrailer');
        const backgroundVideo = document.getElementById('homeFeatureTrailerBackground');

        if (video) {
            try { video.pause(); } catch { }
            video.classList.remove('is-active');
            video.muted = true;
            video.removeAttribute('src');
            video.load();
            video.onplaying = null;
            video.onended = null;
            video.onerror = null;
            video.onloadedmetadata = null;
        }

        if (backgroundVideo) {
            try { backgroundVideo.pause(); } catch { }
            backgroundVideo.removeAttribute('src');
            backgroundVideo.load();
        }

        try { youtubePlayer?.destroy?.(); } catch { }
        youtubePlayer = null;
        youtubeCleanerReady = false;
        resetYoutubeHost();
        resetTrailerAspect();
        if (options.resumeAudio !== false) restoreDoorpiAudio();
    }

    function stopTrailer(options = {}) {
        if (trailerTimer) {
            clearTimeout(trailerTimer);
            trailerTimer = null;
        }

        const stage = document.getElementById('homeFeatureStage');
        const shouldFade = options.fade === true &&
            document.body.classList.contains('home-trailer-playing') &&
            !document.body.classList.contains('home-trailer-suspended');

        clearTrailerMediaTimers();
        stage?.classList.remove('is-trailer-playing');
        document.body.classList.remove('home-trailer-playing');
        document.body.classList.remove('home-trailer-suspended');
        document.body.classList.remove('home-trailer-cinema');
        cinemaConsumedKeys.clear();
        syncTrailerFullscreenHint();
        preparedTrailerCard = null;
        trailerPlayRequested = false;
        fullscreenHintShown = false;

        if (trailerExitTimer) {
            clearTimeout(trailerExitTimer);
            trailerExitTimer = null;
        }

        if (shouldFade) {
            trailerExitTimer = setTimeout(() => {
                trailerExitTimer = null;
                disposeTrailerMedia(options);
            }, TRAILER_EXIT_FADE_MS);
            return;
        }

        disposeTrailerMedia(options);
    }

    function youtubeEmbedUrl(source) {
        try {
            const url = new URL(source);
            const host = url.hostname.toLowerCase().replace(/^www\./, '');
            let id = '';
            if (host === 'youtu.be') id = url.pathname.split('/').filter(Boolean)[0] || '';
            else if (host.endsWith('youtube.com')) {
                if (url.pathname === '/watch') id = url.searchParams.get('v') || '';
                else if (/^\/(?:shorts|embed)\//.test(url.pathname)) id = url.pathname.split('/')[2] || '';
            }
            if (!/^[a-zA-Z0-9_-]{6,20}$/.test(id)) return '';
            return id;
        } catch { return ''; }
    }

    function activateTrailer(card, media) {
        const stage = document.getElementById('homeFeatureStage');
        const cardId = card.dataset.id || card.dataset.gameId || '';
        if (currentActiveCard !== card || !stage || stage.dataset.cardId !== cardId) return;
        media?.classList.add('is-active');
        stage.classList.add('is-trailer-playing');
        document.body.classList.remove('home-trailer-suspended');
        document.body.classList.add('home-trailer-playing');
        syncTrailerAudioOwnership();
        syncTrailerFullscreenHint();
        if (!fullscreenHintShown) {
            fullscreenHintShown = true;
            showTrailerFullscreenHint();
        }
    }

    function suspendYoutubeTrailerSurface(player) {
        clearTrailerMediaTimers();
        leaveTrailerCinemaMode();
        if (!document.body.classList.contains('home-trailer-playing')) return;
        document.body.classList.add('home-trailer-suspended');
        document.body.classList.remove('home-trailer-playing');
        document.getElementById('homeFeatureStage')?.classList.remove('is-trailer-playing');
        syncTrailerFullscreenHint();
        try {
            player?.mute?.();
            player?.setVolume?.(0);
        } catch { }
    }

    function revealYoutubeTrailer(card, player) {
        if (!trailerPlayRequested || preparedTrailerCard !== card || currentActiveCard !== card || !player) return;
        const frame = player.getIframe?.();
        const wasVisible = document.body.classList.contains('home-trailer-playing');
        frame?.classList.add('home-trailer-media', 'home-trailer-embed');
        activateTrailer(card, frame || document.getElementById('homeFeatureTrailerEmbed'));
        try {
            player.unMute();
            if (wasVisible) {
                player.setVolume(trailerTargetVolume());
            } else {
                player.setVolume(0);
                fadeTrailerVolume(value => {
                    if (youtubePlayer === player) player.setVolume(value);
                });
            }
        } catch { }
    }

    window.setHomeTrailerVolume = value => {
        const safeVolume = Math.max(0, Math.min(100, Number(value) || 0));
        try {
            if (youtubePlayer && document.body.classList.contains('home-trailer-playing')) {
                youtubePlayer.setVolume(safeVolume);
            }
        } catch { }

        const video = document.getElementById('homeFeatureTrailer');
        if (video && !video.paused) video.volume = safeVolume / 100;
    };

    function scheduleYoutubeReveal(card, player) {
        if (!trailerPlayRequested || preparedTrailerCard !== card || currentActiveCard !== card) return;
        if (youtubeRevealTimer) clearTimeout(youtubeRevealTimer);
        const stableFor = youtubePlaybackStartedAt ? performance.now() - youtubePlaybackStartedAt : 0;
        const wait = Math.max(0, 180 - stableFor);
        youtubeRevealTimer = setTimeout(() => {
            youtubeRevealTimer = null;
            if (youtubePlayer !== player || player.getPlayerState?.() !== window.YT?.PlayerState?.PLAYING) return;
            revealYoutubeTrailer(card, player);
        }, wait);
    }

    function finishTrailerCycle(card, player = null) {
        if (preparedTrailerCard !== card || currentActiveCard !== card) return;
        clearTrailerMediaTimers();
        trailerPlayRequested = false;
        document.body.classList.remove('home-trailer-playing', 'home-trailer-suspended', 'home-trailer-cinema');
        cinemaConsumedKeys.clear();
        syncTrailerFullscreenHint();
        document.getElementById('homeFeatureStage')?.classList.remove('is-trailer-playing');

        if (player) {
            try {
                player.mute();
                player.setVolume(0);
                player.pauseVideo();
                player.seekTo(0, true);
            } catch { }
        } else {
            const video = document.getElementById('homeFeatureTrailer');
            const backgroundVideo = document.getElementById('homeFeatureTrailerBackground');
            if (video) {
                try { video.pause(); video.currentTime = 0; } catch { }
                video.muted = true;
                video.volume = 0;
            }
            if (backgroundVideo) {
                try { backgroundVideo.pause(); backgroundVideo.currentTime = 0; } catch { }
            }
        }

        restoreDoorpiAudio();
        if (trailerTimer) clearTimeout(trailerTimer);
        trailerTimer = setTimeout(() => {
            trailerTimer = null;
            if (preparedTrailerCard === card && currentActiveCard === card) playPreparedTrailer(card);
        }, 3000);
    }

    function ensureYoutubeApi() {
        if (window.YT?.Player) return Promise.resolve(window.YT);
        if (youtubeApiPromise) return youtubeApiPromise;
        youtubeApiPromise = new Promise((resolve, reject) => {
            const previousReady = window.onYouTubeIframeAPIReady;
            const timeout = setTimeout(() => reject(new Error('YouTube API timeout')), 12000);
            window.onYouTubeIframeAPIReady = () => {
                try { previousReady?.(); } catch { }
                clearTimeout(timeout);
                resolve(window.YT);
            };
            if (!document.querySelector('script[data-doorpi-youtube-api]')) {
                const script = document.createElement('script');
                script.src = 'https://www.youtube.com/iframe_api';
                script.dataset.doorpiYoutubeApi = 'true';
                script.onerror = () => {
                    clearTimeout(timeout);
                    youtubeApiPromise = null;
                    reject(new Error('YouTube API unavailable'));
                };
                document.head.appendChild(script);
            }
        }).catch(error => {
            youtubeApiPromise = null;
            throw error;
        });
        return youtubeApiPromise;
    }

    function playPreparedTrailer(card) {
        if (preparedTrailerCard !== card || currentActiveCard !== card) return;
        if (document.hidden || window._isExternalAppRunning || document.querySelector('.edit-modal-overlay, .artwork-wizard-overlay')) return;
        trailerPlayRequested = true;

        if (youtubePlayer) {
            try {
                youtubePlayer.playVideo();
                if (youtubePlayer.getPlayerState?.() === window.YT?.PlayerState?.PLAYING) {
                    scheduleYoutubeReveal(card, youtubePlayer);
                }
            } catch { }
            return;
        }

        const video = document.getElementById('homeFeatureTrailer');
        const backgroundVideo = document.getElementById('homeFeatureTrailerBackground');
        if (!video?.src) return;
        video.volume = 0;
        video.muted = false;
        Promise.resolve(video.play()).catch(() => {
            if (preparedTrailerCard !== card) return;
            video.muted = true;
            return video.play().then(() => {
                setTimeout(() => { if (preparedTrailerCard === card) video.muted = false; }, 80);
            });
        }).catch(() => stopTrailer());
        if (backgroundVideo?.src) {
            try {
                backgroundVideo.currentTime = video.currentTime || 0;
                backgroundVideo.play()?.catch(() => {});
            } catch { }
        }
    }

    function prepareTrailer(card) {
        if (currentActiveCard !== card || card.dataset.channel !== 'games') return;
        const source = (card.dataset.trailerSource || '').trim();
        if (!source) return;
        const isLocal = source.startsWith('https://data.local/');
        if (!isLocal && navigator.onLine === false) return;
        const youtubeId = youtubeEmbedUrl(source);
        if (youtubeId && window.__doorpiHomeTrailerExtensionReady !== true) return;

        const video = document.getElementById('homeFeatureTrailer');
        const embed = document.getElementById('homeFeatureTrailerEmbed');
        const backgroundVideo = document.getElementById('homeFeatureTrailerBackground');
        if (!video || !embed || !backgroundVideo) return;
        preparedTrailerCard = card;
        trailerPlayRequested = false;

        if (youtubeId) {
            youtubeCleanerReady = false;
            ensureYoutubeApi().then(YT => {
                if (preparedTrailerCard !== card || currentActiveCard !== card) return;
                youtubePlayer = new YT.Player(embed, {
                    videoId: youtubeId,
                    width: Math.max(1920, window.innerWidth),
                    height: Math.max(1080, Math.ceil(window.innerWidth * 9 / 16)),
                    playerVars: {
                        autoplay: 0,
                        controls: 0,
                        disablekb: 1,
                        fs: 0,
                        iv_load_policy: 3,
                        modestbranding: 1,
                        playsinline: 1,
                        rel: 0
                    },
                    events: {
                        onReady: event => {
                            if (preparedTrailerCard !== card) return;
                            try {
                                event.target.mute();
                                event.target.setVolume(0);
                                event.target.playVideo();
                            } catch { }
                        },
                        onStateChange: event => {
                            if (preparedTrailerCard !== card || currentActiveCard !== card) return;
                            if (event.data === YT.PlayerState.PLAYING) {
                                if (!youtubePlaybackStartedAt) youtubePlaybackStartedAt = performance.now();
                                scheduleYoutubeReveal(card, event.target);
                            } else if (event.data === YT.PlayerState.ENDED) {
                                finishTrailerCycle(card, event.target);
                            } else if (event.data === YT.PlayerState.PAUSED || event.data === YT.PlayerState.BUFFERING) {
                                suspendYoutubeTrailerSurface(event.target);
                            }
                        },
                        onError: () => stopTrailer()
                    }
                });
            }).catch(() => stopTrailer());
            return;
        }

        video.onplaying = () => {
            if (preparedTrailerCard !== card || currentActiveCard !== card) return;
            activateTrailer(card, video);
            video.muted = false;
            fadeTrailerVolume(value => {
                if (preparedTrailerCard === card) video.volume = Math.max(0, Math.min(1, value / 100));
            });
            if (!backgroundVideo.src) return;
            try {
                backgroundVideo.currentTime = video.currentTime || 0;
                backgroundVideo.play()?.catch(() => {});
            } catch { }
        };
        video.onended = () => {
            if (preparedTrailerCard === card && currentActiveCard === card) finishTrailerCycle(card);
        };
        video.onerror = () => stopTrailer();
        video.onloadedmetadata = () => {
            if (preparedTrailerCard !== card || !video.videoWidth || !video.videoHeight) return;
            const ratio = video.videoWidth / video.videoHeight;
            applyTrailerAspect(ratio);
            if (ratio < 1.55 && !backgroundVideo.src) {
                backgroundVideo.src = source;
                backgroundVideo.load();
            }
        };
        video.loop = false;
        video.muted = true;
        backgroundVideo.loop = false;
        backgroundVideo.muted = true;
        video.src = source;
        video.load();
    }

    function start(card) {
        window._stopBlobBg?.(); // ← NOVO: para blob imediatamente ao focar card

        const channel = card.dataset.channel;
        if (channel === 'media' && window.getCurrentHomeTab?.() !== 'media') return;
        if (channel === 'stores' && window.getCurrentHomeTab?.() !== 'stores') return;
        window.updateHomeFeatureStage?.(card, { animate: false });

        if (currentActiveCard && currentActiveCard !== card) {
            stop(currentActiveCard);
        }
        currentActiveCard = card;

        if (heroTimer) clearTimeout(heroTimer);
        if (animTimer) clearTimeout(animTimer);
        if (trailerTimer) clearTimeout(trailerTimer);

        const bgSrc = card.dataset.staticVertical || card.dataset.vertical;
        const heroSrc = channel === 'stores'
            ? (card.dataset.staticHero || card.dataset.hero || bgSrc)
            : (card.dataset.staticHero || card.dataset.hero
                || card.dataset.staticHorizontal || card.dataset.horizontal
                || bgSrc);

        // ← MUDANÇA: logoSrc removido — triggerAnimations assume controle total do logo
        const heroDelay = window._gpNavigating ? 120 : 60;
        const animDelay = window._gpNavigating ? 380 : 250;

        heroTimer = setTimeout(() => {
            if (currentActiveCard === card && typeof switchHeroBackground === 'function') {
                switchHeroBackground(bgSrc, null, heroSrc, { card }); // null = não setar logo aqui
                window.updateHomeFeatureStage?.(card);
            }
        }, heroDelay);

        animTimer = setTimeout(() => {
            if (currentActiveCard === card) {
                triggerAnimations(card);
            }
        }, animDelay);

        if (channel === 'games' && card.dataset.trailerSource) {
            trailerTimer = setTimeout(() => {
                if (document.hidden || window.isNavMenuOpen || window.DoorpiQuickPanel?.isOpen() || currentActiveCard !== card) return;
                prepareTrailer(card);
                if (preparedTrailerCard === card) playPreparedTrailer(card);
            }, TRAILER_START_DELAY_MS);
        }
    }

    function stop(card) {
        if (currentActiveCard === card) {
            currentActiveCard = null;
            if (heroTimer) clearTimeout(heroTimer);
            if (animTimer) clearTimeout(animTimer);
            stopTrailer({ fade: true });
        }

        const img = card.querySelector('img');
        if (!img) return;

        const isFeatured = card.classList.contains('featured');
        const staticSrc = isFeatured
            ? _doorpiFeaturedCardSrc(card)
            : _doorpiRestingCardSrc(card);

        // Só reverte se o src atual já é diferente — evita flicker desnecessário
        if (staticSrc && img.src && !img.src.endsWith(staticSrc)) {
            img.src = staticSrc;
        }

        const stage = document.getElementById('homeFeatureStage');
        const cardId = card.dataset.id || card.dataset.gameId || card.dataset.appId || '';
        if (stage?.dataset.cardId === cardId) {
            window.updateHomeFeatureStage?.(card, { animate: false });
            const bgSrc = card.dataset.staticVertical || card.dataset.vertical || '';
            const heroSrc = card.dataset.staticHero || card.dataset.hero
                || card.dataset.staticHorizontal || card.dataset.horizontal
                || bgSrc;
            if (typeof switchHeroBackground === 'function') {
                switchHeroBackground(bgSrc, null, heroSrc, { card });
            }
        }
    }

    window.stopHomeFeatureTrailer = stopTrailer;
    window.releaseHomeTrailerCinemaControllerKeys = direction => {
        const heldDirection = String(direction || '').toUpperCase();
        for (const key of cinemaConsumedKeys) {
            const keyDirection = cinemaDirectionByKey[key];
            if (keyDirection && keyDirection !== heldDirection)
                cinemaConsumedKeys.delete(key);
        }
    };
    document.addEventListener('visibilitychange', () => { if (document.hidden) stopTrailer(); });
    window.addEventListener('offline', stopTrailer);
    document.addEventListener('keydown', registerTrailerInteraction, true);
    document.addEventListener('keyup', event => {
        const key = event.code || event.key || '';
        const direction = cinemaDirectionByKey[key];
        if (direction && window.isDoorpiNativeDirectionHeld?.(direction)) return;
        cinemaConsumedKeys.delete(key);
    }, true);
    document.addEventListener('pointerdown', registerTrailerInteraction, true);
    document.addEventListener('wheel', registerTrailerInteraction, { capture: true, passive: false });
    document.addEventListener('touchstart', registerTrailerInteraction, { capture: true, passive: false });
    document.addEventListener('pointermove', event => {
        if (document.body.classList.contains('home-trailer-cinema')) registerTrailerInteraction(event);
    }, { capture: true, passive: false });

    function triggerAnimations(card) {
        const isFeatured = card.classList.contains('featured');

        const isStore = card.dataset.channel === 'stores';
        const animSrc = card.dataset.vertical;
        const staticSrc = isFeatured
            ? _doorpiFeaturedCardSrc(card)
            : _doorpiRestingCardSrc(card);

        if (animSrc && animSrc !== staticSrc) {
            const img = card.querySelector('img');
            if (img) safeLoadImage(img, animSrc, () => currentActiveCard === card);
        }

        // O foco do card vertical inicia também a arte horizontal da vitrine.
        window.updateHomeFeatureStage?.(card, { animate: true });

        const liveBgSrc = card.dataset.vertical || card.dataset.staticVertical || '';
        const liveHeroSrc = card.dataset.hero || card.dataset.staticHero
            || card.dataset.horizontal || card.dataset.staticHorizontal
            || liveBgSrc;
        if (typeof switchHeroBackground === 'function') {
            switchHeroBackground(liveBgSrc, null, liveHeroSrc, { card });
        }

        // updateHomeFeatureStage owns the logo, including animated/static fallback.
    }

    // Versão estável — sem decode(), sem double rAF, sem off-thread.
    // Usa onload clássico: o browser carrega o arquivo completo antes de
    // aplicar, então GIF/APNG/WebP animado funcionam nativamente e sem piscar.
    function safeLoadImage(targetEl, src, isActiveFn, onComplete) {
        if (!src) return;

        if (targetEl.src && targetEl.src.endsWith(src)) {
            if (isActiveFn() && onComplete) onComplete();
            return;
        }

       
        targetEl.__req = Symbol();

        targetEl.onload = null;
        targetEl.onerror = null;

        targetEl.onload = function () {
            targetEl.onload = null;
            targetEl.onerror = null;
            if (!isActiveFn()) return;
            if (onComplete) onComplete();
        };

        targetEl.onerror = function () {
            targetEl.onload = null;
            targetEl.onerror = null;
            if (!isActiveFn()) return;
            if (onComplete) onComplete();
        };

        targetEl.src = src;
    }

    return { start, stop };
})();

window.pauseDoorpiArtworkForTransition = function (element) {
    const card = element?.closest?.('.card:not(.add-card):not(.loading-card)');
    if (!card) return;

    CardInteraction.stop(card);

    const heroStatic = card.dataset.staticHero
        || card.dataset.staticHorizontal
        || card.dataset.staticVertical
        || '';
    const heroImg = document.getElementById('heroImage');
    if (heroStatic && heroImg && !(heroImg.src || '').endsWith(heroStatic)) {
        heroImg.src = heroStatic;
    }

    const gridBg = document.getElementById('gridBgImg');
    if (heroStatic && gridBg && !(gridBg.src || '').endsWith(heroStatic)) {
        gridBg.src = heroStatic;
    }

    // stop() restores the static presentation through its single artwork owner.
};

window.resumeDoorpiArtworkAfterTransition = function (element) {
    const card = element?.closest?.('.card:not(.add-card):not(.loading-card)')
        || document.activeElement?.closest?.('.card:not(.add-card):not(.loading-card)');
    if (!card) return;

    requestAnimationFrame(() => {
        requestAnimationFrame(() => {
            if (!document.contains(card)) return;
            CardInteraction.start(card);
        });
    });
};


const CardRenderer = (() => {
    if (!document.getElementById('admin-lock-card-styles')) {
        const s = document.createElement('style');
        s.id = 'admin-lock-card-styles';
        s.textContent = `
            .card.admin-locked, .nav-vertical-card.admin-locked { filter: grayscale(.55) brightness(.72); opacity: .56; }
            .card.admin-locked:focus, .card.admin-locked:hover,
            .card.featured.admin-locked:focus, .card.featured.admin-locked:hover,
            .nav-vertical-card.admin-locked.nav-focused-el,
            .nav-vertical-card.admin-locked:focus, .nav-vertical-card.admin-locked:hover {
                opacity: .56 !important;
                filter: grayscale(.55) brightness(.72);
            }
            .admin-lock-icon {
                position: absolute;
                z-index: 5;
                background: rgba(0,0,0,.72);
                border: 1px solid rgba(255,255,255,.26);
                color: rgba(255,255,255,.9);
                display: inline-flex;
                align-items: center;
                justify-content: center;
                pointer-events: none;
                box-shadow: 0 8px 22px rgba(0,0,0,.38);
            }
            .admin-lock-icon svg { width: 58%; height: 58%; display: block; }
            .card .admin-lock-icon {
                top: clamp(10px, 0.8vw, 16px);
                right: clamp(10px, 0.8vw, 16px);
                width: clamp(34px, 2.2vw, 46px);
                height: clamp(34px, 2.2vw, 46px);
                border-radius: 50%;
            }
            .nav-vertical-card .admin-lock-icon {
                left: 50%;
                top: 50%;
                width: clamp(38px, 4.2vw, 70px);
                height: clamp(38px, 4.2vw, 70px);
                border-radius: 50%;
                transform: translate(-50%, -50%);
                background: rgba(0,0,0,.66);
                backdrop-filter: blur(4px);
                -webkit-backdrop-filter: blur(4px);
            }
        `;
        document.head.appendChild(s);
    }
    if (!document.getElementById('bulk-silent-card-styles')) {
        const s = document.createElement('style');
        s.id = 'bulk-silent-card-styles';
        s.textContent = `
            @keyframes doorpiBulkCardFadeIn {
                from { opacity: 0; transform: translateY(10px); }
                to { opacity: 1; transform: translateY(0); }
            }
            .card.bulk-silent-card {
                animation: doorpiBulkCardFadeIn .65s ease both !important;
                transition: none !important;
            }
            .card.bulk-silent-card::before,
            .card.bulk-silent-card::after {
                animation: none !important;
                transition: none !important;
            }
        `;
        document.head.appendChild(s);
    }

    const LOCK_ICON_SVG = `
        <svg viewBox="0 0 24 24" fill="none" aria-hidden="true">
            <rect x="5.5" y="10" width="13" height="10" rx="2.2" stroke="currentColor" stroke-width="2"/>
            <path d="M8.5 10V7.5a3.5 3.5 0 0 1 7 0V10" stroke="currentColor" stroke-width="2" stroke-linecap="round"/>
        </svg>`;

    function _safeIconBase64(value) {
        return String(value || '').replace(/"/g, '&quot;').trim();
    }

    function _safeFallbackName(value) {
        return String(value || 'App').trim().replace(/[&<>"']/g, char => ({
            '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;'
        }[char]));
    }

    function _fallbackMarkup(iconBase64, name) {
        const safeIcon = _safeIconBase64(iconBase64);
        if (safeIcon) {
            return `
                <img class="media-card-fallback-blur" src="data:image/png;base64,${safeIcon}" alt="" />
                <img class="media-card-fallback-icon" src="data:image/png;base64,${safeIcon}" alt="" />
            `;
        }

        return `<span class="media-card-fallback-name">${_safeFallbackName(name)}</span>`;
    }

    function _syncFallback(card, iconBase64, name = '') {
        const fallbackEl = card?.querySelector?.('.media-card-fallback');
        if (!fallbackEl) return;
        const nextIcon = _safeIconBase64(iconBase64);
        const nextName = String(name || card.querySelector?.('.title')?.textContent || 'App').trim() || 'App';
        if (fallbackEl.dataset.iconBase64 === nextIcon && fallbackEl.dataset.fallbackName === nextName) return;
        fallbackEl.dataset.iconBase64 = nextIcon;
        fallbackEl.dataset.fallbackName = nextName;
        fallbackEl.innerHTML = _fallbackMarkup(nextIcon, nextName);
    }

    function _syncAdminLockIcon(card, locked) {
        let icon = card.querySelector('.admin-lock-icon');
        if (locked) {
            if (!icon) {
                icon = document.createElement('div');
                icon.className = 'admin-lock-icon';
                icon.innerHTML = LOCK_ICON_SVG;
                card.appendChild(icon);
            }
        } else {
            icon?.remove();
        }
        card.querySelector('.admin-lock-tooltip')?.remove();
    }

    const _pool = [];
    const MAX_POOL = 24;

    function _getCard() {
        return _pool.pop() || _makeShell();
    }

    function _makeShell() {
        const card = document.createElement('div');
        card.innerHTML = `
            <img decoding="async" loading="lazy" alt="" />
            <div class="title"></div>
            <div class="media-card-fallback" aria-hidden="true"></div>
        `;
        return card;
    }

    function _recycle(card) {
        card._abortCtrl?.abort();
        card._abortCtrl = null;

        // Avisa a interação que este card morreu
        CardInteraction.stop(card);

        for (const key of Object.keys(card.dataset)) delete card.dataset[key];

        card.className = 'card';
        card.style.order = '';

        const img = card.querySelector('img');
        if (img) { img.src = ''; img.onload = null; img.onerror = null; img.style.display = ''; }

        const title = card.querySelector('.title');
        if (title) title.textContent = '';

        const fallback = card.querySelector('.media-card-fallback');
        if (fallback) { fallback.innerHTML = ''; fallback.style.display = ''; delete fallback.dataset.iconBase64; }

        Array.from(card.children).forEach(child => {
            if (!child.classList.contains('title') &&
                !child.classList.contains('media-card-fallback') &&
                child.tagName !== 'IMG') {
                child.remove();
            }
        });

        if (_pool.length < MAX_POOL) _pool.push(card);
    }

    function _selectedImageSrc(item, isFeatured) {
        const canUseLiveAsStatic = !item.isAnimated;
        return item.staticVertical || (canUseLiveAsStatic ? item.vertical : '')
            || item.staticHorizontal || item.horizontal || '';
    }

    function _queueStaticExtraction(card, item) {
        if (typeof processImage !== 'function') return;

        const queue = (src, dsKey, imageType) => {
            const processingKey = `processing_${dsKey}`;
            if (!src || item[dsKey] || card.dataset[dsKey] || card.dataset[processingKey]) return;
            card.dataset[processingKey] = 'true';
            Promise.resolve(processImage(card, src, dsKey, imageType, item.id))
                .finally(() => { delete card.dataset[processingKey]; });
        };

        queue(item.vertical, 'staticVertical', 'GridStatic');
        queue(item.horizontal, 'staticHorizontal', 'HorizontalStatic');
        queue(item.hero, 'staticHero', 'HeroStatic');
        queue(item.logo, 'staticLogo', 'LogoStatic');
    }

    const webIconColors = new Map();

    async function sampleWebIconColor(src) {
        const image = new Image();
        image.crossOrigin = 'anonymous';
        image.src = src;
        await image.decode();
        const canvas = document.createElement('canvas');
        canvas.width = canvas.height = 24;
        const ctx = canvas.getContext('2d');
        ctx.drawImage(image, 0, 0, 24, 24);
        const pixels = ctx.getImageData(0, 0, 24, 24).data;
        const buckets = new Map();
        let opaque = 0;
        for (let i = 0; i < pixels.length; i += 4) {
            if (pixels[i + 3] < 160) continue;
            opaque++;
            const r = pixels[i], g = pixels[i + 1], b = pixels[i + 2];
            if (Math.max(r, g, b) - Math.min(r, g, b) < 48) continue;
            const key = ((r >> 6) << 4) | ((g >> 6) << 2) | (b >> 6);
            const bin = buckets.get(key) || { count: 0, r: 0, g: 0, b: 0 };
            bin.count++; bin.r += r; bin.g += g; bin.b += b;
            buckets.set(key, bin);
        }
        const best = [...buckets.values()].sort((a, b) => b.count - a.count)[0];
        if (!best || best.count < opaque * .06) return 'transparent';
        const rgb = [best.r, best.g, best.b].map(sum => Math.round(sum / best.count));
        return 'rgba(' + rgb.join(',') + ',.24)';
    }

    function syncWebIconBackground(card) {
        const src = card.dataset.vertical;
        const automatic = card.dataset.channel === 'media' && card.dataset.appType === 'browser' &&
            /^https:\/\/data\.local\/images\/grid\/web_[a-f0-9]{10}_[a-f0-9]{16}\.(png|jpg|webp)$/i.test(src);
        card.classList.toggle('web-manifest-icon', automatic);
        card.style.removeProperty('--web-icon-halo');
        if (!automatic) return;
        if (!webIconColors.has(src)) webIconColors.set(src, sampleWebIconColor(src).catch(() => 'transparent'));
        webIconColors.get(src).then(color => {
            if (card.dataset.vertical === src && card.classList.contains('web-manifest-icon'))
                card.style.setProperty('--web-icon-halo', color);
        });
    }

    function _syncCardData(card, item, isFeatured) {
        card.dataset.id = item.id || '';
        card.dataset.channel = item.channel || '';
        card.dataset.appType = item.appType || '';
        if (item.channel === 'games') {
            card.dataset.gameId = item.id || '';
            card.dataset.source = item.source || '';
            delete card.dataset.appId;
            delete card.dataset.appUrl;
        } else {
            card.dataset.appId = item.id || '';
            card.dataset.appUrl = item.url || '';
            delete card.dataset.gameId;
        }
        card.dataset.name = item.name || '';
        card.dataset.vertical = item.vertical || '';
        syncWebIconBackground(card);
        card.dataset.horizontal = item.horizontal || '';
        card.dataset.hero = item.hero || '';
        card.dataset.igdbHero = String(item.heroSourceUrl?.startsWith('https://images.igdb.com/') === true);
        card.dataset.logo = item.logo || '';
        card.dataset.staticVertical = item.staticVertical || '';
        card.dataset.staticHorizontal = item.staticHorizontal || '';
        card.dataset.staticHero = item.staticHero || '';
        card.dataset.staticLogo = item.staticLogo || '';
        card.dataset.trailerSource = item.trailerSource || '';
        card.dataset.trailerType = item.trailerType || '';
        card.dataset.iconBase64 = item.iconBase64 || '';
        card.dataset.assetQuery = item.assetQuery || item.AssetQuery || '';
        card.dataset.path = item.path || '';
        card.dataset.launchUrl = item.launchUrl || '';
        card.dataset.launchCommand = item.launchCommand || '';
        card.dataset.emulatorId = item.emulatorId || '';
        card.dataset.emulatorName = item.emulatorName || '';
        card.dataset.emulatorDiscPaths = JSON.stringify(item.emulatorDiscPaths || []);
        card.dataset.totalPlaytimeMinutes = String(item.totalPlaytimeMinutes || 0);
        card.dataset.lastSessionMinutes = String(item.lastSessionMinutes || 0);
        card.dataset.isAnimated = item.isAnimated ? 'true' : 'false';
        if (item.disableGamepadControl != null) {
            card.dataset.disableGamepadControl = item.disableGamepadControl ? 'true' : 'false';
        }
        if (item.channel === 'media') {
            card.dataset.mediaHistoryCategory = item.mediaHistoryCategory || item.MediaHistoryCategory || 'auto';
        }
        card.dataset.isAdminLocked = item.isAdminLocked ? 'true' : 'false';
        card.dataset.adminLockReason = item.adminLockReason || '';
        card.classList.toggle('admin-locked', !!item.isAdminLocked);

        const titleEl = card.querySelector('.title');
        if (titleEl) titleEl.textContent = item.name || '';

        _syncAdminLockIcon(card, !!item.isAdminLocked);

        _syncFallback(card, item.iconBase64 || '', item.name || '');
        const fallbackEl = card.querySelector('.media-card-fallback');

        const img = card.querySelector('img');
        const src = _selectedImageSrc(item, isFeatured);

        if (!src) {
            card.classList.add('no-art');
            if (img) img.style.display = 'none';
            if (fallbackEl) fallbackEl.style.display = '';
            return;
        }

        card.classList.remove('no-art');
        if (fallbackEl) fallbackEl.style.display = 'none';
        if (img) {
            img.onload = () => { if (fallbackEl) fallbackEl.style.display = 'none'; };
            img.onerror = () => {
                img.style.display = 'none';
                card.classList.add('no-art');
                if (fallbackEl) fallbackEl.style.display = '';
            };
            img.style.display = '';
            if (img.getAttribute('src') !== src) img.src = src;
        }

        _queueStaticExtraction(card, item);
    }

    function _buildCard(item, isFeatured) {
        const card = _getCard();
        const ctrl = new AbortController();
        card._abortCtrl = ctrl;
        const { signal } = ctrl;

        card.classList.add('card');
        if (item.channel === 'media') card.classList.add('media-card');
        if (isFeatured) card.classList.add('featured');
        if (window.AppStore.queries.isNew(item.id)) {
            card.classList.add('new-game');
        }

        card.tabIndex = 0;
        card.dataset.badgeNew = typeof t === 'function' ? t('badgeNew') : 'Novo';
        card.dataset.name = item.name || '';
        card.dataset.id = item.id;
        card.dataset.channel = item.channel;
        card.dataset.appType = item.appType;
        card.dataset.isAnimated = item.isAnimated ? 'true' : 'false';
        card.dataset.isAdminLocked = item.isAdminLocked ? 'true' : 'false';
        card.dataset.adminLockReason = item.adminLockReason || '';
        card.classList.toggle('admin-locked', !!item.isAdminLocked);

        card.dataset.vertical = item.vertical || '';
        syncWebIconBackground(card);
        card.dataset.horizontal = item.horizontal || '';
        card.dataset.hero = item.hero || '';
        card.dataset.igdbHero = String(item.heroSourceUrl?.startsWith('https://images.igdb.com/') === true);
        card.dataset.logo = item.logo || '';
        card.dataset.staticVertical = item.staticVertical || '';
        card.dataset.staticHorizontal = item.staticHorizontal || '';
        card.dataset.staticHero = item.staticHero || '';
        card.dataset.staticLogo = item.staticLogo || '';
        card.dataset.trailerSource = item.trailerSource || '';
        card.dataset.trailerType = item.trailerType || '';
        card.dataset.iconBase64 = item.iconBase64 || '';
        card.dataset.path = item.path || '';
        card.dataset.launchUrl = item.launchUrl || '';
        card.dataset.launchCommand = item.launchCommand || '';
        card.dataset.emulatorId = item.emulatorId || '';
        card.dataset.emulatorName = item.emulatorName || '';
        card.dataset.emulatorDiscPaths = JSON.stringify(item.emulatorDiscPaths || []);
        card.dataset.totalPlaytimeMinutes = String(item.totalPlaytimeMinutes || 0);
        card.dataset.lastSessionMinutes = String(item.lastSessionMinutes || 0);

        if (item.channel === 'games') {
            card.dataset.gameId = item.id;
            card.dataset.source = item.source || '';
        } else {
            card.dataset.appId = item.id;
            card.dataset.appUrl = item.url || '';
            card.dataset.adminStoreBlocked = item.adminStoreBlocked ? 'true' : 'false';
            card.dataset.steamForceAccountSelection = item.steamForceAccountSelection ? 'true' : 'false';
            card.dataset.shareMode = item.shareMode || 'private';
            card.dataset.sharedWithUserId = item.sharedWithUserId || '';
            card.dataset.sharedWithUserIds = JSON.stringify(item.sharedWithUserIds || []);
            card.dataset.sharedWithUserNames = JSON.stringify(item.sharedWithUserNames || []);
            card.dataset.ownerUserId = item.ownerUserId || '';
            card.dataset.sharedFromOther = item.sharedFromOther ? 'true' : 'false';
            card.dataset.sharedFromName = item.sharedFromName || '';

   
            let dgc = !!(item.disableGamepadControl || item.DisableGamepadControl);
            if (window._mediaGamepadConfig && window._mediaGamepadConfig[item.id] !== undefined) {
                dgc = window._mediaGamepadConfig[item.id];
            }
            card.dataset.disableGamepadControl = dgc ? 'true' : 'false';
            card.dataset.mediaHistoryCategory = item.mediaHistoryCategory || item.MediaHistoryCategory || 'auto';

        }

        const img = card.querySelector('img');
        const titleEl = card.querySelector('.title');
        const fallbackEl = card.querySelector('.media-card-fallback');

        titleEl.textContent = item.name;
        _syncFallback(card, item.iconBase64 || '', item.name || '');
        window.applyRuntimeStateToCard?.(card);

        if (item.isAdminLocked) {
            _syncAdminLockIcon(card, true);
        }

        const staticSrc = _selectedImageSrc(item, isFeatured);

        if (fallbackEl) fallbackEl.style.display = staticSrc ? 'none' : '';
        if (!staticSrc) {
            card.classList.add('no-art');
        }

        if (staticSrc) {
            img.src = staticSrc;
            img.onload = () => { if (fallbackEl) fallbackEl.style.display = 'none'; };
            img.onerror = () => {
                img.style.display = 'none';
                card.classList.add('no-art');
                if (fallbackEl) fallbackEl.style.display = '';
            };
        }

        if (item.channel === 'media' && (item.shareMode !== 'private' || item.sharedFromOther)) {
            const badge = document.createElement('div');
            badge.className = 'title';
            badge.style.cssText = 'font-size:0.65em;color:rgba(120,190,255,.95);bottom:8px;';
            badge.textContent = item.sharedFromOther
                ? (typeof t === 'function' ? t('sharedFromOther') : 'Compartilhado')
                : (typeof t === 'function' ? t('sharedAccount') : 'Conta compartilhada');
            card.appendChild(badge);
        }

        card.addEventListener('mouseenter', () => CardInteraction.start(card), { signal });
        card.addEventListener('mouseleave', () => CardInteraction.stop(card), { signal });

        card.addEventListener('focus', () => {
            if (typeof pendingInteractionCard !== 'undefined') pendingInteractionCard = card;
            if (typeof signalNavigation === 'function') signalNavigation();
            CardInteraction.start(card);
        }, { signal });

        card.addEventListener('blur', () => {
            if (typeof pendingInteractionCard !== 'undefined' && pendingInteractionCard === card)
                pendingInteractionCard = null;
            CardInteraction.stop(card);
        }, { signal });

        card.addEventListener('click', () => {
            if (item.isAdminLocked) {
                window.showDoorpiToast?.(
                    typeof t === 'function' ? t('adminBlockedTitle', 'Bloqueado pelo administrador') : 'Bloqueado pelo administrador',
                    typeof t === 'function' ? t('adminBlockedSubtitle', 'Esta loja foi privada para esta conta.') : 'Esta loja foi privada para esta conta.'
                );
                return;
            }

            const launchId = item.channel === 'games' ? (item.launchUrl || item.path) : item.url;
            const hasConflict = window._handleSessionConflictFromLaunch?.(item, launchId) === true;
            if (hasConflict) return;

            if (item.channel === 'games') {
                const launch = (discPath = '') => {
                    window.AppStore.mutations.trackOpened(item.id);
                    window.suspendDoorpiGameInput?.();
                    postToHost({
                        action: 'launch',
                        path: launchId,
                        discPath,
                        errorMsg: typeof t === 'function' ? t('msgErrorLaunch') : 'Erro ao iniciar'
                    });
                };
                if (Array.isArray(item.emulatorDiscPaths) && item.emulatorDiscPaths.length > 1 &&
                    window.openEmulatorDiscSelector?.(item, launch)) return;
                launch();
            } else if (item.channel === 'stores') {
                window.AppStore.mutations.trackOpened(item.id);
                window.isStoreSessionActive = true;
                postToHost({ action: 'openStore', storeId: item.id || launchId });
            } else {
                window.AppStore.mutations.trackOpened(item.id);
                window.isMediaAppActive = true;
                window._rememberLaunchedWebAppForConflict?.(item, launchId);
                postToHost({
                    action: 'launchMediaApp', url: launchId, appType: item.appType,
                    toastTitle: typeof t === 'function' ? t('toastCopied') : '', toastSub: typeof t === 'function' ? t('toastReturning') : ''
                });
            }
        }, { signal });

        if (typeof processImage === 'function') {
            if (item.vertical && !item.staticVertical)
                processImage(card, item.vertical, 'staticVertical', 'GridStatic', item.id);

            if (item.horizontal && !item.staticHorizontal)
                processImage(card, item.horizontal, 'staticHorizontal', 'HorizontalStatic', item.id);

            if (item.hero && !item.staticHero)
                processImage(card, item.hero, 'staticHero', 'HeroStatic', item.id);

            if (item.logo && !item.staticLogo)
                processImage(card, item.logo, 'staticLogo', 'LogoStatic', item.id);
        }

        return card;
    }

    function renderBatch(channel, items, gridEl, anchorEl) {
        const fragment = document.createDocumentFragment();
        items.forEach((item, i) => {
            const card = _buildCard(item, i === 0);
            fragment.appendChild(card);
        });

        gridEl.querySelectorAll('.loading-card').forEach(c => c.remove());

        const old = Array.from(gridEl.querySelectorAll('.card:not(.add-card):not(.loading-card)'));
        old.forEach(_recycle);
        old.forEach(c => c.remove());

        anchorEl ? gridEl.insertBefore(fragment, anchorEl) : gridEl.appendChild(fragment);
        _doorpiSyncFeaturedCardArt(gridEl);
    }

    function prependCard(item, gridEl, anchorEl) {
        const card = _buildCard(item, true);
        const existing = Array.from(gridEl.querySelectorAll('.card:not(.add-card):not(.loading-card)'));

        if (existing.length >= 12) {
            const last = existing[existing.length - 1];
            _recycle(last);
            last.remove();
        }

        existing.forEach(c => {
            c.classList.remove('featured');
            const img = c.querySelector('img');
            if (img) {
                const src = c.dataset.staticVertical || (c.dataset.isAnimated !== 'true' ? c.dataset.vertical : '');
                if (src) img.src = src;
            }
        });

        gridEl.insertBefore(card, gridEl.firstElementChild);
        _doorpiSyncFeaturedCardArt(gridEl);
        return card;
    }

    function removeCard(id, gridEl) {
        const card = gridEl.querySelector(`.card[data-id="${CSS.escape(id)}"]`);
        if (!card) return;

        card.classList.add('removing');
        setTimeout(() => { _recycle(card); card.remove(); }, 280);
    }

    function reorderDOM(items, gridEl, anchorEl) {
        const cardMap = new Map();
        const isStoresGrid = gridEl?.id === 'storesGrid';

        gridEl.querySelectorAll('.card:not(.add-card):not(.loading-card)').forEach(c => {
            cardMap.set(c.dataset.id, c);
        });

        items.forEach(item => {
            const card = cardMap.get(item.id);
            if (card) gridEl.insertBefore(card, anchorEl);
        });

        const first = items[0];
        if (first && !isStoresGrid) {
            cardMap.forEach((card, id) => {
                const shouldBeFeatured = id === first.id;
                card.classList.toggle('featured', shouldBeFeatured);
            });
        }
        _doorpiSyncFeaturedCardArt(gridEl);
    }

    function applyPatch(id, patch, gridEl) {
        const card = gridEl.querySelector(`.card[data-id="${CSS.escape(id)}"]`);
        if (!card) return;
        const hasOwn = key => Object.prototype.hasOwnProperty.call(patch, key);
        const nextId = hasOwn('id') && patch.id ? patch.id : id;
        if (nextId !== id) {
            card.dataset.id = nextId;
            if (card.dataset.gameId !== undefined) card.dataset.gameId = nextId;
            if (card.dataset.appId !== undefined) card.dataset.appId = nextId;
        }
        if (hasOwn('name')) card.dataset.name = patch.name || '';
        if (hasOwn('path')) card.dataset.path = patch.path || '';
        if (hasOwn('launchUrl')) card.dataset.launchUrl = patch.launchUrl || '';
        if (hasOwn('launchCommand')) card.dataset.launchCommand = patch.launchCommand || '';
        const artworkChanged = [
            'staticVertical', 'staticHorizontal', 'staticHero', 'staticLogo',
            'vertical', 'horizontal', 'hero', 'logo'
        ].some(hasOwn);

        if (patch.name != null) {
            const titleEl = card.querySelector('.title');
            if (titleEl) titleEl.textContent = patch.name;
        }

        if (hasOwn('staticVertical')) card.dataset.staticVertical = patch.staticVertical || '';
        if (hasOwn('staticHorizontal')) card.dataset.staticHorizontal = patch.staticHorizontal || '';
        if (hasOwn('staticHero')) card.dataset.staticHero = patch.staticHero || '';
        if (hasOwn('staticLogo')) card.dataset.staticLogo = patch.staticLogo || '';
        if (hasOwn('vertical')) {
            card.dataset.vertical = patch.vertical || '';
            syncWebIconBackground(card);
        }
        if (hasOwn('horizontal')) card.dataset.horizontal = patch.horizontal || '';
        if (hasOwn('hero')) {
            if (card.dataset.hero !== patch.hero) card.dataset.igdbHero = 'false';
            card.dataset.hero = patch.hero || '';
        }
        if (hasOwn('heroSourceUrl')) card.dataset.igdbHero = String(patch.heroSourceUrl.startsWith('https://images.igdb.com/'));
        if (hasOwn('logo')) card.dataset.logo = patch.logo || '';
        if (hasOwn('iconBase64')) card.dataset.iconBase64 = patch.iconBase64 || '';
        if (hasOwn('trailerSource')) card.dataset.trailerSource = patch.trailerSource || '';
        if (hasOwn('trailerType')) card.dataset.trailerType = patch.trailerType || '';
        if (hasOwn('isAnimated')) card.dataset.isAnimated = String(!!patch.isAnimated);
        if (hasOwn('totalPlaytimeMinutes')) card.dataset.totalPlaytimeMinutes = String(Number(patch.totalPlaytimeMinutes) || 0);
        if (hasOwn('lastSessionMinutes')) card.dataset.lastSessionMinutes = String(Number(patch.lastSessionMinutes) || 0);
        if (patch.iconBase64 != null || patch.name != null) {
            _syncFallback(card, card.dataset.iconBase64 || '', patch.name || card.querySelector('.title')?.textContent || '');
        }
        if (patch.shareMode) card.dataset.shareMode = patch.shareMode;
        if (patch.disableGamepadControl != null) card.dataset.disableGamepadControl = String(patch.disableGamepadControl);
        if (patch.mediaHistoryCategory) card.dataset.mediaHistoryCategory = patch.mediaHistoryCategory;
        const img = card.querySelector('img');
        if (img && artworkChanged) {
            const cardSrc = card.classList.contains('featured')
                ? _doorpiFeaturedCardSrc(card)
                : _doorpiRestingCardSrc(card);
            card.classList.toggle('no-art', !cardSrc);
            const fallbackEl = card.querySelector('.media-card-fallback');
            if (fallbackEl) fallbackEl.style.display = cardSrc ? 'none' : '';
            _doorpiSetCardImage(card, cardSrc);
            img.style.display = cardSrc ? '' : 'none';

            // A atualização incremental também precisa iniciar a geração do frame
            // estático. Enquanto ele não existir, artes animadas permanecem ocultas.
            _queueStaticExtraction(card, {
                id,
                vertical: card.dataset.vertical || '',
                horizontal: card.dataset.horizontal || '',
                hero: card.dataset.hero || '',
                logo: card.dataset.logo || '',
                staticVertical: card.dataset.staticVertical || '',
                staticHorizontal: card.dataset.staticHorizontal || '',
                staticHero: card.dataset.staticHero || '',
                staticLogo: card.dataset.staticLogo || ''
            });
        }

        const stage = document.getElementById('homeFeatureStage');
        const cardId = card.dataset.id || card.dataset.gameId || card.dataset.appId || '';
        const isCurrentFeature = stage?.dataset.cardId === cardId
            || document.activeElement === card
            || card.matches(':hover');
        if (artworkChanged && isCurrentFeature) {
            const animateArtwork = document.activeElement === card || card.matches(':hover');
            window.updateHomeFeatureStage?.(card, { animate: animateArtwork });
            const bgSrc = card.dataset.staticVertical || card.dataset.vertical || '';
            const heroSrc = animateArtwork
                ? (card.dataset.hero || card.dataset.staticHero
                    || card.dataset.horizontal || card.dataset.staticHorizontal || bgSrc)
                : (card.dataset.staticHero || card.dataset.hero
                || card.dataset.staticHorizontal || card.dataset.horizontal
                || bgSrc);
            if (typeof switchHeroBackground === 'function') {
                switchHeroBackground(bgSrc, null, heroSrc, { card });
            }
        }
        if ((hasOwn('totalPlaytimeMinutes') || hasOwn('lastSessionMinutes')) &&
            stage?.dataset.cardId === cardId) {
            window.updateHomeFeatureStage?.(card, { animate: false });
        }
    }

    function syncDOM(channel, items, gridEl, anchorEl, opts = {}) {
        const silent = !!opts.silent;
        const existingCards = Array.from(gridEl.querySelectorAll('.card:not(.add-card):not(.loading-card)'));
        const firstPositions = new Map();
        if (!silent) {
            existingCards.forEach(c => firstPositions.set(c.dataset.id, c.getBoundingClientRect()));
        }

        const existingMap = new Map();
        existingCards.forEach(c => existingMap.set(c.dataset.id, c));

        const isUpdate = existingCards.length > 0;
        const hasSkeletons = gridEl.querySelectorAll('.loading-card').length > 0;

        items.forEach((item, index) => {
            const isFeatured = channel !== 'stores' && index === 0;
            let card = existingMap.get(item.id);

            if (card) {
                _syncCardData(card, item, isFeatured);
                if (card.classList.contains('featured') !== isFeatured) {
                    card.classList.toggle('featured', isFeatured);
                }
                gridEl.insertBefore(card, anchorEl);
            } else {
                card = _buildCard(item, isFeatured);
                if (silent && !window._userSwitching) {
                    card.classList.add('bulk-silent-card');
                    setTimeout(() => card.classList.remove('bulk-silent-card'), 750);
                }
                if (!silent && isUpdate && index > 0 && !hasSkeletons) {
                    card.classList.add('promoted-up');
                    setTimeout(() => card.classList.remove('promoted-up'), 500);
                }
                gridEl.insertBefore(card, anchorEl);
            }
        });

        if (!silent) {
            existingCards.forEach(card => {
                const newPos = card.getBoundingClientRect();
                const oldPos = firstPositions.get(card.dataset.id);

                if (oldPos && (oldPos.left !== newPos.left || oldPos.top !== newPos.top)) {
                    const deltaX = oldPos.left - newPos.left;
                    const deltaY = oldPos.top - newPos.top;

                    card.style.transition = 'none';
                    card.style.transform = `translate(${deltaX}px, ${deltaY}px)`;

                    requestAnimationFrame(() => {
                        card.style.transition = '';
                        card.style.transform = '';
                    });
                }
            });
        }

        gridEl.querySelectorAll('.loading-card').forEach(c => c.remove());

        const newIds = new Set(items.map(i => i.id));
        existingCards.forEach(c => {
            if (!newIds.has(c.dataset.id) && !c.classList.contains('removing')) {
                _recycle(c);
                c.remove();
            }
        });
        _doorpiSyncFeaturedCardArt(gridEl);
    }
    return { renderBatch, prependCard, removeCard, reorderDOM, applyPatch, syncDOM };
})();
// Short directional feedback; changing tabs never waits for its animation.
(function injectScrollTabTransitions() {
    if (document.getElementById('doorpiTabTransitions')) {
        document.getElementById('doorpiTabTransitions').remove();
    }

    const style = document.createElement('style');
    style.id = 'doorpiTabTransitions';
    style.textContent = `
        /* ABA DA ESQUERDA (Jogos) */
        @keyframes slideInFromLeft {
            0% {
                opacity: 0;
                transform: translateX(-12px);
            }
            100% {
                opacity: 1;
                transform: translateX(0);
            }
        }

        /* ABA DA DIREITA (Mídia) */
        @keyframes slideInFromRight {
            0% {
                opacity: 0;
                transform: translateX(12px);
            }
            100% {
                opacity: 1;
                transform: translateX(0);
            }
        }

        #gameGrid,
        #view-apps.active {
            /* 'both' é a mágica: aplica opacidade 0 antes de iniciar, matando a piscada */
            animation: slideInFromLeft var(--doorpi-shell-motion-panel) cubic-bezier(.22,1,.36,1) both !important;
            will-change: transform, opacity;
            backface-visibility: hidden; /* Força 2D por hardware, evita tremulação nos pixels */
        }

        #mediaGrid,
        #storesGrid,
        #view-media-apps.active,
        #view-folders.active {
            animation: slideInFromRight var(--doorpi-shell-motion-panel) cubic-bezier(.22,1,.36,1) both !important;
            will-change: transform, opacity;
            backface-visibility: hidden;
        }
        @media (prefers-reduced-motion: reduce) {
            #gameGrid, #mediaGrid, #storesGrid, #view-apps.active,
            #view-media-apps.active, #view-folders.active { animation:none !important; }
        }
`;
    document.head.appendChild(style);
})();

// ── Reseta o fundo imediatamente ao clicar ou focar em qualquer aba/menu lateral ───────────
document.addEventListener('mousedown', (e) => {
    if (e.target.closest('.nav-menu, .menu-tab, .nav-item, .nav-btn')) {
        if (typeof clearHero === 'function') {
            clearHero(true); 
        }
    }
}, true);

document.addEventListener('focusin', (e) => {

    if (e.target.closest('.nav-menu, .menu-tab, .nav-item, .nav-btn')) {
        if (typeof clearHero === 'function') {
            clearHero(true);
        }
    }
}, true);
