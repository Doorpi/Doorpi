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

