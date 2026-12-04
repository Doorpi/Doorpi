    function _ensureThemeSettingsStyles() {
        if (!document.getElementById('doorpiThemeSettingsStyles')) {
            const style = document.createElement('style');
            style.id = 'doorpiThemeSettingsStyles';
            style.textContent = __doorpiCss("injected-styles/nav-menu/theme-settings.css");
            document.head.appendChild(style);
        }
    }

    let introSelection = null, introRequest = '', introError = '', introReturnId = '';
    let introReading = false;
    let personalizationSection = 'intro';
    let personalizationPreviewChoice = 'assinatura';
    let personalizationFromQuick = false;
    let introPreviewLoadTimer;

    function _startPersonalization(fromQuick) {
        _settingsSubView = 'personalization';
        _systemSubView = null;
        _settingsReturnToRoot = false;
        personalizationSection = 'intro';
        personalizationPreviewChoice = introSelection?.id || 'assinatura';
        personalizationFromQuick = fromQuick;
    }

    function requestIntroSettings(action, id) {
        if (introRequest) return;
        introRequest = String(performance.now());
        introReading = action === 'requestIntroSettings';
        introError = '';
        introReturnId = introReading ? '' : document.activeElement?.id || '';
        postToHost({ action, id, revision: introSelection?.revision, requestId: introRequest });
        refreshIntroSettings();
    }

    function refreshIntroSettings() {
        const panel = document.getElementById('personalizationPanel');
        if (!panel) return;
        const state = introSelection;
        const busy = !!introRequest;
        for (const button of panel.querySelectorAll('[data-intro-id]')) {
            const id = button.dataset.introId;
            const selected = id === state?.id;
            button.setAttribute('aria-pressed', String(selected));
            button.querySelector('.personalization-selected').hidden = !selected;
        }
        panel.querySelector('#introImportLabel').textContent = _t(state?.hasVideo ? 'personalizationReplaceVideo' : 'personalizationChooseVideo');
        panel.querySelector('#introFileName').textContent = state?.name || _t('personalizationVideoFormats');
        panel.querySelector('#introUseSavedVideo').hidden = !state?.hasVideo || state.id === 'custom';
        if (personalizationSection === 'intro') _refreshIntroPreviewMedia(panel);
        panel.querySelector('#achievementSoundName').textContent = state?.soundName || _t('personalizationSoundDefault');
        panel.querySelector('#achievementSoundReset').hidden = !state?.soundName;
        panel.querySelector('#introRetry').hidden = busy || !!state || !introError;
        panel.querySelector('#introStatus').textContent = introError || (busy && !introReading ? _t('personalizationWorking') : '');
        panel.querySelector('#introStatus').classList.toggle('is-error', !!introError);
        for (const control of panel.querySelectorAll('[data-personalization-setting]')) {
            control.setAttribute('aria-disabled', String(busy || !state));
        }

        const previewState = panel.querySelector('#personalizationPreviewState');
        if (previewState) {
            const inUse = personalizationSection === 'intro' && state?.id === personalizationPreviewChoice;
            previewState.textContent = inUse ? _t('personalizationInUse') : '';
            previewState.hidden = !inUse;
        }

        const focused = document.activeElement;
        const previous = _contentItems[_contentIdx];
        _contentItems = [...panel.querySelectorAll('button:not(:disabled)')].filter(button => !button.closest('[hidden]'));
        const returnTarget = !busy && introReturnId ? document.getElementById(introReturnId) : null;
        const fallbackAction = introReturnId === 'achievementSoundReset' ? panel.querySelector('#achievementSoundImport')
            : introReturnId === 'introUseSavedVideo' ? panel.querySelector('#introImport') : null;
        const current = [previous, focused, returnTarget, fallbackAction, panel.querySelector('[data-personalization-nav].is-current')]
            .find(item => _contentItems.includes(item));
        _contentIdx = Math.max(0, _contentItems.indexOf(current));
        if (!busy) introReturnId = '';
        if (current !== previous && !_topbarFocus && !window.isDoorpiFileBrowserOpen?.()) _updateContentFocus();
    }

    function _syncPersonalizationItems(panel) {
        const focused = document.activeElement;
        _contentItems = [...panel.querySelectorAll('button:not(:disabled)')].filter(button => !button.closest('[hidden]'));
        const index = _contentItems.indexOf(focused);
        if (index >= 0) _contentIdx = index;
        else _contentIdx = Math.max(0, Math.min(_contentIdx, _contentItems.length - 1));
    }

    function _personalizationPreviewTarget(item) {
        return item.dataset.personalizationAction || item.dataset.introId || item.dataset.personalizationPane;
    }

    function _togglePersonalizationActions(panel, button) {
        const options = panel.querySelectorAll('.personalization-choice[aria-controls]');
        const expand = button.getAttribute('aria-expanded') !== 'true';
        for (const option of options) {
            const expanded = option === button && expand;
            option.setAttribute('aria-expanded', String(expanded));
            panel.querySelector('#' + option.getAttribute('aria-controls')).hidden = !expanded;
        }
        _setPersonalizationPreview(_personalizationPreviewTarget(button));
        _syncPersonalizationItems(panel);
        _contentIdx = _contentItems.indexOf(button);
        _updateContentFocus();
    }

    function _navigatePersonalization(key) {
        const from = _contentItems[_contentIdx];
        if (!from) return true;
        const panel = document.getElementById('personalizationPanel');
        const preview = panel?.querySelector('#personalizationPreview');
        const navItems = _contentItems.filter(item => item.hasAttribute('data-personalization-nav'));
        const previewItems = _contentItems.filter(item => preview?.contains(item));
        const navForSection = () => navItems.find(item =>
            personalizationSection === 'intro'
                ? item.dataset.personalizationPane === 'intro' && item.dataset.introId === personalizationPreviewChoice
                : item.dataset.personalizationPane === personalizationSection) || navItems[0];
        const focusItem = item => {
            if (!_contentItems.includes(item)) return false;
            if (navItems.includes(item)) _setPersonalizationPreview(_personalizationPreviewTarget(item));
            _contentIdx = _contentItems.indexOf(item);
            _updateContentFocus();
            return true;
        };

        if (navItems.includes(from)) {
            if (key === 'ArrowUp' || key === 'ArrowDown') {
                const index = navItems.indexOf(from);
                const next = navItems[index + (key === 'ArrowDown' ? 1 : -1)];
                if (next) return focusItem(next);
                if (key === 'ArrowDown' && previewItems[0]) return focusItem(previewItems[0]);
                if (key === 'ArrowUp') return focusItem(panel.querySelector('#personalizationBack'));
                return true;
            }
            if (from.dataset.personalizationAction && key === 'ArrowLeft') return focusItem(navForSection());
            if (!from.dataset.personalizationAction && key === 'ArrowRight') {
                const target = navItems.find(item => item.dataset.personalizationAction === _personalizationPreviewTarget(from)) || previewItems[0];
                if (target) return focusItem(target);
                return true;
            }
            return true;
        }

        if (previewItems.includes(from)) {
            if (key === 'ArrowUp' || key === 'ArrowDown') {
                const index = previewItems.indexOf(from);
                const next = previewItems[index + (key === 'ArrowDown' ? 1 : -1)];
                if (next) return focusItem(next);
                if (key === 'ArrowUp') return focusItem(navForSection());
                return true;
            }
            if (key === 'ArrowLeft') return focusItem(navForSection());
            return true;
        }

        if (key === 'ArrowUp' && from.id === 'personalizationBack') {
            _setTopbarFocus(true);
            return true;
        }
        if (key === 'ArrowDown' || key === 'ArrowRight' || key === 'ArrowUp') return focusItem(navForSection());
        return true;
    }

    window.chrome?.webview?.addEventListener('message', event => {
        let data = event.data;
        try { if (typeof data === 'string') data = JSON.parse(data); } catch { return; }
        if (data?.type === 'probeIntroVideo') {
            const video = document.createElement('video');
            video.muted = true;
            video.preload = 'auto';
            const done = ok => {
                video.onloadeddata = video.onerror = null;
                clearTimeout(timer);
                video.removeAttribute('src'); video.load();
                postToHost({ action: 'introVideoProbeResult', file: data.file, ok });
            };
            const timer = setTimeout(() => done(false), 15000);
            video.onloadeddata = () => done(video.videoWidth > 0 && video.videoHeight > 0);
            video.onerror = () => done(false);
            video.src = 'https://data.local/intros/videos/' + encodeURIComponent(data.file);
        } else if (data?.type === 'introSettingsState' && data.requestId === introRequest) {
            introRequest = '';
            introReading = false;
            introSelection = data.selection;
            introError = data.error || '';
            refreshIntroSettings();
        }
    });
    window.addEventListener('message', event => {
        if (event.origin !== location.origin) return;
        const stage = document.getElementById('personalizationStage');
        if (!stage) return;
        const frame = [...stage.querySelectorAll('.personalization-preview-film')].find(item =>
            event.source === item.contentWindow);
        if (!frame) return;
        const selected = frame.dataset.preview === stage.dataset.preview;
        const type = event.data?.type;
        if (type === 'doorpi:intro-preview:prepared') {
            frame.dataset.prepared = 'true';
            if (selected) _playIntroPreview(stage, frame);
        } else if (type === 'doorpi:intro-preview:error') {
            frame.remove();
            if (selected) _showIntroPreviewScene(stage, 'unavailable');
        } else if (selected && stage.dataset.scene === 'film' && frame.classList.contains('is-ready') &&
            (type === 'doorpi:intro-preview:handoff' || type === 'doorpi:intro-preview:complete')) {
            stage.style.setProperty('--personalization-arrival-time', `${frame.dataset.arrivalMs}ms`);
            stage.dataset.scene = 'arrival';
        }
    });

    const _INTRO_CHOICES = [
        { id: 'assinatura', title: 'personalizationSignature', note: 'personalizationSignatureNote', detail: 'personalizationSignatureDetail',
          duration: 'personalizationDurationShort', kind: 'signature', preview: 'intros/assinatura/index.html?preview=1', arrivalMs: 320 },
        { id: 'doorpi-neon', title: 'personalizationSignatureFull', note: 'personalizationSignatureFullNote', detail: 'personalizationSignatureFullDetail',
          duration: 'personalizationDurationLong', kind: 'neon', preview: 'intros/doorpi-neon/index.html?preview=1', arrivalMs: 520 },
        { id: 'none', title: 'personalizationNoIntro', note: 'personalizationNoIntroNote', detail: 'personalizationNoIntroDetail',
          duration: 'personalizationDurationNone', kind: 'none' },
        { id: 'custom', title: 'personalizationCustomVideo', note: 'personalizationCustomVideoNote', detail: 'personalizationCustomVideoDetail',
          duration: 'personalizationDurationCustom', kind: 'custom', arrivalMs: 360 }
    ];

    function _personalizationIcon(kind) {
        const icons = {
            signature: '<path d="M5 20V6.5L12 3l7 3.5V20"/><path d="M9.5 20v-6h5v6"/>',
            neon: '<path d="m12 3 1.7 4.5L18 9.2l-4.3 1.7L12 15.4l-1.7-4.5L6 9.2l4.3-1.7L12 3Z"/><path d="M18.4 15.2l.8 2.1 2.1.8-2.1.8-.8 2.1-.8-2.1-2.1-.8 2.1-.8.8-2.1Z"/>',
            none: '<circle cx="12" cy="12" r="8"/><path d="m6 18 12-12"/>',
            custom: '<rect x="3" y="5.5" width="18" height="13" rx="2"/><path d="m10 9 5 3-5 3V9Z"/>',
            sound: '<path d="M11 5 6 9H3v6h3l5 4V5Z"/><path d="M15.5 8.5a5 5 0 0 1 0 7"/><path d="M18.5 6a9 9 0 0 1 0 12"/>',
            themes: '<rect x="3" y="3" width="7.5" height="7.5" rx="1.6"/><rect x="13.5" y="3" width="7.5" height="7.5" rx="1.6"/><rect x="3" y="13.5" width="7.5" height="7.5" rx="1.6"/><rect x="13.5" y="13.5" width="7.5" height="7.5" rx="1.6"/>'
        };
        return `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.45" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">${icons[kind] || icons.signature}</svg>`;
    }

    function _setPersonalizationPreview(target) {
        const panel = document.getElementById('personalizationPanel');
        if (!panel || panel.dataset.previewTarget === target) return;
        panel.dataset.previewTarget = target;
        const mode = target === 'sound' || target === 'themes' ? target : 'intro';
        personalizationSection = mode;
        if (mode === 'intro') {
            const choice = _INTRO_CHOICES.find(item => item.id === target) || _INTRO_CHOICES[0];
            personalizationPreviewChoice = choice.id;
            panel.querySelector('#personalizationPreviewTitle').textContent = _t(choice.title);
            panel.querySelector('#personalizationPreviewNote').textContent = _t(choice.detail);
            panel.querySelector('#personalizationPreviewDuration').textContent = _t(choice.duration);
        } else {
            _stopPersonalizationPreview({ keepPrepared: true });
        }
        panel.querySelector('#personalizationIntroPane').hidden = mode !== 'intro';
        panel.querySelector('#personalizationSoundPane').hidden = mode !== 'sound';
        panel.querySelector('#personalizationThemesPane').hidden = mode !== 'themes';
        if (mode === 'intro') _refreshIntroPreviewMedia(panel);
        panel.querySelectorAll('[data-personalization-nav]').forEach(item => {
            const active = !item.dataset.personalizationAction && _personalizationPreviewTarget(item) === target;
            item.classList.toggle('is-current', active);
            if (active) item.setAttribute('aria-current', 'true');
            else item.removeAttribute('aria-current');
        });
        const state = panel.querySelector('#personalizationPreviewState');
        if (state) {
            const inUse = mode === 'intro' && introSelection?.id === personalizationPreviewChoice;
            state.textContent = inUse ? _t('personalizationInUse') : '';
            state.hidden = !inUse;
        }
        _syncPersonalizationItems(panel);
    }

    function _showIntroPreviewScene(stage, scene) {
        clearTimeout(introPreviewLoadTimer);
        _hideIntroPreviewFilm(stage.querySelector('.personalization-preview-film.is-ready'));
        stage.dataset.scene = scene;
    }

    function _hideIntroPreviewFilm(frame) {
        if (!frame) return;
        frame.classList.remove('is-ready');
        frame.contentWindow.postMessage({ type: 'doorpi:intro-preview:stop' }, location.origin);
    }

    function _playIntroPreview(stage, frame) {
        if (frame.classList.contains('is-ready') && stage.dataset.scene === 'film') return;
        clearTimeout(introPreviewLoadTimer);
        _hideIntroPreviewFilm(stage.querySelector('.personalization-preview-film.is-ready'));
        frame.classList.add('is-ready');
        stage.dataset.scene = 'film';
        frame.contentWindow.postMessage({ type: 'doorpi:intro:start', volume: 0 }, location.origin);
    }

    function _stopPersonalizationPreview({ keepPrepared = false } = {}) {
        const stage = document.getElementById('personalizationStage');
        if (!stage) return;
        _showIntroPreviewScene(stage, 'idle');
        if (!keepPrepared) stage.querySelectorAll('.personalization-preview-film').forEach(frame => frame.remove());
        delete stage.dataset.preview;
    }

    function _introPreviewSource(choice) {
        const file = introSelection?.file || '';
        return choice.preview || (choice.id === 'custom' && /^[a-f0-9]{32}\.(mp4|webm)$/.test(file)
            ? 'intros/custom-video.html?preview=1&video=' + encodeURIComponent(file) : '');
    }

    function _warmIntroPreviewFilm(stage, choice, src) {
        const existing = [...stage.querySelectorAll('.personalization-preview-film')].find(frame => frame.dataset.preview === src);
        if (existing) return existing;
        const frame = document.createElement('iframe');
        frame.className = 'personalization-preview-film';
        frame.dataset.preview = src;
        frame.dataset.choice = choice.id;
        frame.dataset.arrivalMs = choice.arrivalMs;
        frame.title = _t(choice.title);
        frame.tabIndex = -1;
        frame.inert = true;
        frame.setAttribute('aria-hidden', 'true');
        frame.setAttribute('sandbox', 'allow-scripts allow-same-origin');
        frame.setAttribute('allow', 'autoplay');
        frame.src = src;
        stage.append(frame);
        return frame;
    }

    function _refreshIntroPreviewMedia(panel) {
        const stage = panel.querySelector('#personalizationStage');
        const choice = _INTRO_CHOICES.find(item => item.id === personalizationPreviewChoice) || _INTRO_CHOICES[0];
        const src = _introPreviewSource(choice);
        const key = src || choice.id;
        const reducedMotion = matchMedia('(prefers-reduced-motion: reduce)').matches;
        const changed = stage.dataset.preview !== key;
        stage.dataset.preview = key;
        if (changed) clearTimeout(introPreviewLoadTimer);

        if (!reducedMotion) {
            for (const candidate of _INTRO_CHOICES) {
                const url = _introPreviewSource(candidate);
                if (candidate.id === 'custom') {
                    const old = stage.querySelector('[data-choice="custom"]');
                    if (old && old.dataset.preview !== url) old.remove();
                }
                if (url) _warmIntroPreviewFilm(stage, candidate, url);
            }
        }
        if (!changed) return;
        if (!src || reducedMotion) {
            _showIntroPreviewScene(stage, choice.id === 'custom' && !src ? 'no-video' : 'profiles');
            return;
        }
        const frame = _warmIntroPreviewFilm(stage, choice, src);
        if (frame.dataset.prepared === 'true') {
            _playIntroPreview(stage, frame);
            return;
        }
        introPreviewLoadTimer = setTimeout(() => {
            if (frame.isConnected && !frame.classList.contains('is-ready') && stage.dataset.preview === key) {
                frame.remove();
                _showIntroPreviewScene(stage, 'unavailable');
            }
        }, 8000);
    }

    function _renderPersonalization(body) {
        _ensureThemeSettingsStyles();
        const label = key => _esc(_t(key));
        body.innerHTML = `<section id="personalizationPanel" class="personalization-panel" aria-labelledby="personalizationTitle">
            <header class="personalization-header">
                <nav class="settings-breadcrumb" aria-label="${label('personalizationTitle')}">
                    <button id="personalizationBack" class="settings-breadcrumb-link" tabindex="-1">‹ ${label(personalizationFromQuick ? 'quickPanel' : 'navSettings')}</button>
                    <span class="settings-breadcrumb-sep" aria-hidden="true">›</span>
                    <span class="settings-breadcrumb-current" aria-current="page">${label('personalizationTitle')}</span>
                </nav>
                <div class="personalization-heading">
                    <h2 id="personalizationTitle">${label('personalizationTitle')}</h2>
                    <p>${label('personalizationBrowseHelp')}</p>
                </div>
            </header>
            <div class="personalization-layout">
                <nav class="personalization-nav" aria-label="${label('personalizationTitle')}">
                    <section class="personalization-group">
                        <span class="personalization-group-title">${label('personalizationSectionIntro')}</span>
                        <div class="personalization-list">
                            ${_INTRO_CHOICES.map(choice => `<button id="intro-choice-${choice.id}" class="personalization-choice" data-personalization-nav data-personalization-pane="intro" data-intro-id="${choice.id}" ${choice.id === 'custom' ? 'aria-controls="personalizationVideoActions" aria-expanded="false"' : 'data-personalization-setting'} tabindex="-1">
                                <span class="personalization-choice-icon">${_personalizationIcon(choice.kind)}</span>
                                <span class="personalization-choice-copy"><strong>${label(choice.title)}</strong><small>${label(choice.note)}</small></span>
                                <span class="personalization-choice-tail"><span class="personalization-selected" aria-hidden="true" hidden>✓</span>${choice.id === 'custom' ? '<span class="personalization-choice-expand" aria-hidden="true"></span>' : ''}</span>
                            </button>`).join('')}
                            <div class="personalization-inline-actions" id="personalizationVideoActions" hidden>
                                <button class="nav-back-btn" id="introImport" data-personalization-nav data-personalization-action="custom" data-personalization-setting tabindex="-1">
                                    <span id="introImportLabel">${label('personalizationChooseVideo')}</span>
                                    <small id="introFileName"></small>
                                </button>
                                <button class="nav-back-btn" id="introUseSavedVideo" data-personalization-nav data-personalization-action="custom" data-personalization-setting tabindex="-1" hidden>${label('personalizationUseSavedVideo')}</button>
                            </div>
                        </div>
                    </section>
                    <section class="personalization-group">
                        <span class="personalization-group-title">${label('personalizationSectionExperience')}</span>
                        <div class="personalization-list">
                            <button id="personalizationSound" class="personalization-choice personalization-section-entry" data-personalization-nav data-personalization-pane="sound" aria-controls="personalizationSoundActions" aria-expanded="false" tabindex="-1">
                                <span class="personalization-choice-icon">${_personalizationIcon('sound')}</span>
                                <span class="personalization-choice-copy"><strong>${label('personalizationSound')}</strong><small>${label('personalizationSoundShort')}</small></span>
                                <span class="personalization-choice-tail" aria-hidden="true"><span class="personalization-choice-expand"></span></span>
                            </button>
                            <div class="personalization-inline-actions" id="personalizationSoundActions" hidden>
                                <button class="nav-back-btn" id="achievementSoundImport" data-personalization-nav data-personalization-action="sound" data-personalization-setting tabindex="-1">
                                    <span>${label('personalizationChooseAudio')}</span>
                                    <small id="achievementSoundName"></small>
                                </button>
                                <button class="nav-back-btn" id="achievementSoundPreview" data-personalization-nav data-personalization-action="sound" data-personalization-setting tabindex="-1">${label('personalizationListen')}</button>
                                <button class="nav-back-btn" id="achievementSoundReset" data-personalization-nav data-personalization-action="sound" data-personalization-setting tabindex="-1">${label('personalizationResetSound')}</button>
                            </div>
                            <button id="personalizationThemes" class="personalization-choice personalization-section-entry" data-personalization-nav data-personalization-pane="themes" tabindex="-1">
                                <span class="personalization-choice-icon">${_personalizationIcon('themes')}</span>
                                <span class="personalization-choice-copy"><strong>${label('personalizationThemes')}</strong><small>${label('personalizationThemesNote')}</small></span>
                                <span class="personalization-choice-tail" aria-hidden="true">›</span>
                            </button>
                        </div>
                    </section>
                </nav>
                <aside class="personalization-preview" id="personalizationPreview">
                    <div class="personalization-pane" id="personalizationIntroPane">
                        <div class="personalization-stage" id="personalizationStage">
                            <div class="personalization-demo-picker" aria-hidden="true">
                                <div class="personalization-demo-heading">
                                    <strong>${label('whoIsPlaying')}</strong>
                                    <span>${label('welcomeBack')}</span>
                                </div>
                                <div class="personalization-demo-profiles">
                                    <span><i>A</i>Alex</span>
                                    <span><i>+</i>${label('newUser')}</span>
                                </div>
                                <span class="personalization-demo-caption">${label('personalizationDemoProfiles')}</span>
                            </div>
                            <p class="personalization-stage-message" data-for="no-video">${label('personalizationPreviewNoVideo')}</p>
                            <p class="personalization-stage-message" data-for="unavailable">${label('personalizationPreviewUnavailable')}</p>
                        </div>
                        <div class="personalization-preview-body">
                            <div class="personalization-preview-heading">
                                <span class="personalization-kicker">${label('personalizationPreviewLabel')}</span>
                                <span class="personalization-preview-state" id="personalizationPreviewState" hidden></span>
                            </div>
                            <h3 id="personalizationPreviewTitle"></h3>
                            <p id="personalizationPreviewNote"></p>
                            <p class="personalization-duration" id="personalizationPreviewDuration"></p>
                        </div>
                    </div>
                    <div class="personalization-pane" id="personalizationSoundPane" hidden>
                        <div class="personalization-stage personalization-stage--sound" aria-hidden="true">${_personalizationIcon('sound')}</div>
                        <div class="personalization-preview-body">
                            <span class="personalization-kicker">${label('personalizationSound')}</span>
                            <h3>${label('personalizationSound')}</h3>
                            <p>${label('personalizationSoundNote')}</p>
                        </div>
                    </div>
                    <div class="personalization-pane" id="personalizationThemesPane" hidden>
                        <div class="personalization-stage personalization-stage--themes" aria-hidden="true">${_personalizationIcon('themes')}</div>
                        <div class="personalization-preview-body">
                            <span class="personalization-kicker">${label('personalizationThemes')}</span>
                            <h3>${label('personalizationThemes')}</h3>
                            <p>${label('personalizationThemesDetail')}</p>
                            <div class="personalization-themes-action">
                                <button id="personalizationOpenThemes" class="personalization-open-themes" tabindex="-1">${label('personalizationOpenThemes')} <span aria-hidden="true">›</span></button>
                            </div>
                        </div>
                    </div>
                </aside>
            </div>
            <div class="personalization-status">
                <p id="introStatus" role="status" aria-live="polite"></p>
                <button class="nav-back-btn" id="introRetry" tabindex="-1" hidden>${label('personalizationRetry')}</button>
            </div>
            <footer class="personalization-hints" aria-hidden="true">
                <span class="gp-hint-item"><span class="gp-face-btn gp-a">A</span>${label('hintConfirm')}</span>
                <span class="gp-hint-item"><span class="gp-face-btn gp-b">B</span>${label('hintBack')}</span>
            </footer>
        </section>`;
        const panel = body.querySelector('#personalizationPanel');
        const openThemes = () => {
            _stopPersonalizationPreview();
            _settingsSubView = 'themes'; _contentIdx = 0; _renderContent('settings'); _updateContentFocus();
        };
        panel.querySelector('#personalizationBack').onclick = () => {
            if (personalizationFromQuick) {
                personalizationFromQuick = false;
                close(() => window.DoorpiQuickPanel?.openMenu?.('personalization'));
                return;
            }
            _stopPersonalizationPreview();
            _settingsSubView = null;
            _renderContent('settings');
            _contentIdx = Math.max(0, _contentItems.findIndex(item => item.id === 'setThemes'));
            _updateContentFocus();
        };
        panel.querySelector('#personalizationThemes').onclick = openThemes;
        panel.querySelector('#personalizationOpenThemes').onclick = openThemes;
        panel.querySelectorAll('button').forEach(button => {
            button.addEventListener('focus', () => {
                const index = _contentItems.indexOf(button);
                if (index < 0) return;
                _contentIdx = index;
                if (_topbarFocus) {
                    _topbarFocus = false;
                    _updateTopbarFocusVisual();
                }
                _updateContentFocus();
            });
        });
        panel.querySelectorAll('[data-personalization-nav]').forEach(button => {
            const previewTarget = _personalizationPreviewTarget(button);
            button.addEventListener('focus', () => _setPersonalizationPreview(previewTarget));
            button.addEventListener('mouseenter', () => {
                _topbarFocus = false;
                _contentIdx = Math.max(0, _contentItems.indexOf(button));
                _setPersonalizationPreview(previewTarget);
                _updateContentFocus();
            });
            if (button.hasAttribute('aria-controls')) {
                button.addEventListener('click', () => _togglePersonalizationActions(panel, button));
            } else if (button.dataset.personalizationPane === 'intro') {
                button.addEventListener('click', () => {
                    if (!introSelection || introRequest) return;
                    const id = button.dataset.introId;
                    if (id !== introSelection.id) requestIntroSettings('saveIntroSettings', id);
                });
            }
        });
        const bind = (selector, action) => {
            panel.querySelector(selector).onclick = () => {
                if (introSelection && !introRequest) requestIntroSettings(action);
            };
        };
        bind('#introImport', 'importIntroVideo');
        panel.querySelector('#introUseSavedVideo').onclick = () => {
            if (introSelection?.hasVideo && !introRequest) requestIntroSettings('saveIntroSettings', 'custom');
        };
        bind('#achievementSoundImport', 'importAchievementSound');
        bind('#achievementSoundReset', 'resetAchievementSound');
        panel.querySelector('#achievementSoundPreview').onclick = () => {
            if (introSelection && !introRequest) postToHost({ action: 'previewAchievementSound' });
        };
        panel.querySelector('#introRetry').onclick = () => requestIntroSettings('requestIntroSettings');
        _contentItems = [];
        _setPersonalizationPreview(personalizationSection === 'intro' ? personalizationPreviewChoice : personalizationSection);
        _contentIdx = Math.max(0, _contentItems.indexOf(panel.querySelector('[data-personalization-nav].is-current')));
        refreshIntroSettings();
        if (!introRequest) requestIntroSettings('requestIntroSettings');
    }

    function _renderThemes(body) {
        _ensureThemeSettingsStyles();
        body.innerHTML = `<section id="themeSettingsRoot" class="theme-settings">
            <header class="theme-settings-header">
                <div class="theme-settings-heading">
                    <nav class="settings-breadcrumb" aria-label="${_esc(_t('personalizationTitle'))}">
                        <button class="settings-breadcrumb-link" id="themeSettingsBack" tabindex="-1">‹ ${_esc(_t('personalizationTitle'))}</button>
                        <span class="settings-breadcrumb-sep" aria-hidden="true">›</span>
                        <span class="settings-breadcrumb-current" aria-current="page">${_esc(_t('personalizationThemes'))}</span>
                    </nav>
                    <div class="nav-settings-subheader"><h2>${_esc(_t('personalizationThemes'))}</h2></div>
                </div>
                <div class="theme-settings-actions"><button id="themeImportPackage" class="nav-back-btn" tabindex="-1">${_esc(_t('personalizationImportTheme'))}</button><button id="themeRestoreDefault" class="nav-back-btn theme-restore" tabindex="-1">${_esc(_t('personalizationResetTheme'))}</button></div>
            </header>
            <div class="theme-settings-areas theme-settings-groups" role="group" aria-label="Escopo do tema">
                <button id="theme-group-system" data-theme-group="system" class="theme-area" tabindex="-1">Temas do sistema</button>
                <button id="theme-area-login" data-theme-area="login" class="theme-area" tabindex="-1">Tela de Perfis</button>
            </div>
            <div class="theme-settings-areas theme-settings-modules" role="group" aria-label="Módulos do sistema">${[['system','Temas'],['home','Home'],['nav-menu','Menu principal'],['profile',_t('navProfile')],['side-panels','Menus laterais'],['popups','Popups']].map(([id,label])=>`<button id="theme-area-${id}" data-theme-area="${id}" class="theme-area" tabindex="-1">${label}</button>`).join('')}</div>
            <p class="theme-settings-description" id="themeSettingsOwner"></p>
            <div class="theme-settings-status-row"><p id="themeSettingsStatus" class="theme-settings-status" role="status" aria-live="polite"></p><button id="themeSettingsRetry" class="nav-back-btn" tabindex="-1" hidden>Tentar novamente</button></div>
            <div id="themeSettingsList" class="theme-settings-list" role="group" aria-label="Temas instalados"></div>
        </section>`;
        body.querySelector('#themeSettingsBack').addEventListener('click', () => {
            _leaveThemeSettings();
        });
        body.querySelector('#themeRestoreDefault').addEventListener('click', () => { void window.DoorpiThemeSelection?.resetAll(); });
        body.querySelector('#themeImportPackage').addEventListener('click', () => { if(!window.DoorpiThemeSelection?.getState().busy) void window.DoorpiThemeSelection?.importPackage(); });
        body.querySelector('#themeSettingsRetry').addEventListener('click',()=>{void window.DoorpiThemeSelection?.refresh();});
        body.querySelectorAll('[data-theme-area]').forEach(button=>button.addEventListener('click',()=>window.DoorpiThemeSelection?.selectPart(button.dataset.themeArea)));
        body.querySelector('[data-theme-group]').addEventListener('click',()=>window.DoorpiThemeSelection?.selectPart('system'));
        window.DoorpiThemeSelection?.selectPart('system');
        if (window.DoorpiThemeSelection?.getState().profileId !== String(window._doorpiCurrentUserId || ''))
            void window.DoorpiThemeSelection?.refresh();
        _refreshThemeSettings();
        const selected = _contentItems.findIndex(button => button.dataset.themeId === window.DoorpiThemeSelection?.getState().activeId);
        if (selected >= 0) { _contentIdx = selected; _updateContentFocus(); }
    }

    function _leaveThemeSettings() {
        personalizationSection = 'themes';
        _settingsSubView = 'personalization'; _contentIdx = 0; _renderContent('settings');
        const index = _contentItems.findIndex(button => button.id === 'personalizationThemes');
        if (index >= 0) _contentIdx = index;
        _setTopbarFocus(false); _updateContentFocus();
    }

    function _refreshThemeSettings() {
        if (!window.isNavMenuOpen || _settingsSubView !== 'themes' || CATS[_catIdx]?.id !== 'settings') return;
        const root = document.getElementById('themeSettingsRoot');
        if (!root) return;
        const state = window.DoorpiThemeSelection?.getState() || { themes: [], activeId: 'default', busy: false, error: 'Não foi possível carregar a seleção de temas.' };
        const list = root.querySelector('#themeSettingsList');
        const part=state.part||'home';
        const themes=state.themes.filter(theme=>theme.id==='default'||(part==='system'
            ? ['home','nav-menu','side-panels','popups'].every(area=>(theme.parts||[]).includes(area))
            : (theme.parts||['home','side-panels']).includes(part)));
        const key = part+'|'+themes.map(theme => theme.id).join('|');
        root.querySelectorAll('[data-theme-area]').forEach(button=>button.setAttribute('aria-pressed',String(button.dataset.themeArea===part)));
        root.querySelector('[data-theme-group]').setAttribute('aria-pressed',String(part!=='login'));
        root.querySelector('.theme-settings-modules').hidden=part==='login';
        root.querySelector('#themeSettingsOwner').textContent=part==='login'?'Tela de perfis: escolha geral deste dispositivo.':part==='system'
            ? 'Aplica Home, menu principal, menus laterais e popups neste perfil. Você pode personalizar cada módulo depois.'+(state.activeId?'':' Combinação personalizada em uso.')
            : 'Escolha salva neste perfil, apenas para este módulo.';
        const activeId = document.activeElement?.id;
        if (list.dataset.catalog !== key) {
            list.replaceChildren(); list.dataset.catalog = key;
            for (const theme of themes) {
                const button = document.createElement('button');
                button.id = `theme-choice-${theme.id}`;
                button.className = 'theme-choice'; button.tabIndex = -1;
                button.dataset.themeId = theme.id;
                const title = document.createElement('span'); title.className = 'theme-choice-name'; title.textContent = theme.name;
                const selected = document.createElement('span'); selected.className = 'theme-choice-state';
                button.append(title, selected); list.appendChild(button);
                button.addEventListener('click', () => {
                    if (theme.id === 'default' || !window.DoorpiThemeSelection.getState().busy)
                        void window.DoorpiThemeSelection.select(theme.id);
                });
            }
        }
        for (const button of list.querySelectorAll('.theme-choice')) {
            const selected = button.dataset.themeId === state.activeId;
            button.classList.toggle('is-selected', selected);
            button.setAttribute('aria-pressed', String(selected));
            button.setAttribute('aria-busy', String(state.busy && selected));
            button.querySelector('.theme-choice-state').textContent = state.busy && selected ? 'Aplicando…' : selected ? 'Em uso' : '';
        }
        const status = root.querySelector('#themeSettingsStatus');
        status.classList.toggle('is-error', !!state.error);
        status.textContent = state.error || (state.busy ? 'Aplicando e salvando o tema…' : '');
        root.querySelector('#themeSettingsRetry').hidden=!state.error||state.busy;
        _contentItems = [...root.querySelectorAll('button')].filter(item => item && !item.disabled && !item.closest('[hidden]'));
        const remembered = _contentItems.findIndex(item => item.id === activeId);
        _contentIdx = remembered >= 0 ? remembered : Math.max(0, Math.min(_contentIdx, _contentItems.length - 1));
        _contentItems.forEach((button, index) => {
            button.onmouseenter = () => { _topbarFocus = false; _contentIdx = index; _updateContentFocus(); };
        });
        if (!_topbarFocus && !window.isDoorpiFileBrowserOpen?.()) _updateContentFocus();
    }
    window.addEventListener('doorpi:theme-selection-state', _refreshThemeSettings);

    function _navLineTarget(items, current, direction) {
        const origin = current.getBoundingClientRect();
        const x = origin.left + origin.width / 2, y = origin.top + origin.height / 2;
        const sign = direction === 'UP' ? -1 : 1;
        const candidates = items.filter(item => item && item !== current && !item.hidden && !item.disabled)
            .map(item => ({ item, rect: item.getBoundingClientRect() }))
            .filter(({ rect }) => rect.width > 0 && rect.height > 0 && (rect.top + rect.height / 2 - y) * sign > 4);
        if (!candidates.length) return null;
        const distance = Math.min(...candidates.map(({ rect }) => Math.abs(rect.top + rect.height / 2 - y)));
        return candidates.filter(({ rect }) => Math.abs(Math.abs(rect.top + rect.height / 2 - y) - distance) < 8)
            .sort((a, b) => Math.abs(a.rect.left + a.rect.width / 2 - x) - Math.abs(b.rect.left + b.rect.width / 2 - x))[0]?.item || null;
    }

    function _navigateThemeSettings(key) {
        if(key==='Escape'||key==='Backspace'){_leaveThemeSettings();return true;}
        const current=_contentItems[_contentIdx];if(!current)return true;
        const rows=_contentItems.filter(item=>item.classList.contains('theme-choice'));
        const headers=_contentItems.filter(item=>item.closest('.theme-settings-header'));
        const areas=_contentItems.filter(item=>item.dataset.themeArea||item.dataset.themeGroup);
        const retry=_contentItems.find(item=>item.id==='themeSettingsRetry');
        const selected=rows.find(item=>item.dataset.themeId===window.DoorpiThemeSelection?.getState().activeId)||rows[0];
        const index=rows.indexOf(current),direction={ArrowUp:'UP',ArrowDown:'DOWN',ArrowLeft:'LEFT',ArrowRight:'RIGHT'}[key];
        let target=null;
        if(index>=0){
            if(key==='ArrowUp')target=index>0?rows[index-1]:retry||document.getElementById('theme-area-'+(window.DoorpiThemeSelection?.getState().part||'home'));
            if(key==='ArrowDown')target=rows[Math.min(rows.length-1,index+1)];
        }else if(headers.includes(current)){
            if(key==='ArrowUp'){
                target=_navLineTarget(headers,current,'UP');
                if(!target){_setTopbarFocus(true);return true;}
            }else if(key==='ArrowDown')target=_navLineTarget(headers,current,'DOWN')||_navLineTarget(areas,current,'DOWN')||selected;
            else target=findSpatialCandidate(headers,current,direction);
        }else if(areas.includes(current)){
            if(key==='ArrowUp')target=_navLineTarget(areas,current,'UP')||_navLineTarget(headers,current,'UP');
            else if(key==='ArrowDown')target=_navLineTarget(areas,current,'DOWN')||retry||selected;
            else target=findSpatialCandidate(areas,current,direction);
        }else if(current===retry){
            if(key==='ArrowUp')target=_navLineTarget(areas,current,'UP');
            else if(key==='ArrowDown')target=selected;
        }
        if(target){_contentIdx=_contentItems.indexOf(target);_updateContentFocus();}
        return true;
    }

