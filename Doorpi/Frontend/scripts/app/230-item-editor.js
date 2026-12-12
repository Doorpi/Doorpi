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
        const returnKey = _getCtxReturnKey(card);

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

        const isGame = !isMediaCard && !isStoreCard;
        const shortcuts = [
            isGame && ['editGameSaves', 'saves', 'profileSavesTitle'],
            canManageSharing && ['editSharingBtn', 'share', 'navSetSharing'],
            canManageBrowser && ['editExtensionsBtn', 'extensions', 'navSetExt']
        ].filter(Boolean);
        const mediaExtras = shortcuts.length ? `
            <div class="edit-shortcuts-grid">
                ${shortcuts.map(([id, icon, label]) => `
                    <button class="edit-shortcut-card" id="${id}" type="button">
                        ${libraryIcon(icon)}${t(label)}
                    </button>`).join('')}
            </div>` : '';

        const trailerHtml = isGame ? `
            <div class="edit-modal-field edit-trailer-field" role="group" aria-labelledby="editTrailerLabel">
                <div class="edit-trailer-summary">
                    <span class="edit-modal-label" id="editTrailerLabel">Trailer</span>
                    <span id="editTrailerStatus" role="status"></span>
                </div>
                <div class="edit-artwork-actions edit-trailer-actions">
                    <button class="edit-artwork-btn" id="editTrailerSearchBtn" type="button">${libraryIcon('search')}YouTube</button>
                    <button class="edit-artwork-btn" id="editTrailerLocalBtn" type="button">${libraryIcon('folder')}${t('editLocalFile')}</button>
                    <button class="edit-artwork-btn" id="editTrailerUrlBtn" type="button" aria-expanded="false" aria-controls="editTrailerUrlRow">${libraryIcon('link')}${t('editTrailerLink')}</button>
                    <button class="edit-artwork-btn is-danger" id="editTrailerRemoveBtn" type="button" title="${t('editRemoveTrailer')}" aria-label="${t('editRemoveTrailer')}">${libraryIcon('trash')}</button>
                </div>
                <div class="edit-trailer-url-row" id="editTrailerUrlRow" hidden>
                    <input class="edit-modal-input" id="editTrailerUrlInput" type="url" aria-label="${t('editTrailerLink')}" autocomplete="off" spellcheck="false" placeholder="https://youtube.com/watch?v=..." />
                </div>
            </div>` : '';

        const overlay = document.createElement('div');
        overlay.className = 'edit-modal-overlay';
        _editOverlay = overlay;

        overlay.innerHTML = `
            <div class="edit-modal" role="dialog" aria-modal="true" aria-label="${modalTitle}">
                <div class="edit-modal-header">
                    ${contextArt ? `<div class="edit-modal-context-art" aria-hidden="true"><img src="${escapeHtml(contextArt)}" /></div>` : ''}
                    <h3 class="edit-modal-title">${modalTitle}</h3>
                </div>
                <div class="edit-modal-body">
                    <div class="edit-modal-field">
                        <label class="edit-modal-label" for="editNameInput">
                            ${typeof t === 'function' ? t('editModalFieldName', 'NOME NA BIBLIOTECA') : 'NOME NA BIBLIOTECA'}
                        </label>
                        <input class="edit-modal-input" id="editNameInput" type="text" autocomplete="off" spellcheck="false" />
                    </div>
                    ${canEditLaunchTarget ? `
                    <div class="edit-modal-field">
                        <label class="edit-modal-label" for="editLaunchCommandInput">
                            ${canEditWebUrl
                                ? (typeof t === 'function' ? t('editWebAppUrlLabel', 'URL DO SITE') : 'URL DO SITE')
                                : (typeof t === 'function' ? t('editLaunchCommandLabel', 'CAMINHO') : 'CAMINHO')}
                        </label>
                        <div class="edit-command-row">
                            <input class="edit-modal-input" id="editLaunchCommandInput" type="text" autocomplete="off" spellcheck="false" tabindex="0" />
                            ${canEditWebUrl ? '' : `
                            <button class="modal-btn secondary edit-command-browse" id="editBrowseLaunchCommandBtn" type="button" tabindex="0">
                                ${libraryIcon('folder')}${t('editLaunchCommandBrowse')}
                            </button>`}
                        </div>
                    </div>` : ''}
                    ${canConfigureMediaHistory ? `
                    <div class="edit-modal-field">
                        <label class="edit-modal-label">${typeof t === 'function' ? t('mediaHistoryCategoryLabel', 'CATEGORIA') : 'CATEGORIA'}</label>
                        <div class="edit-category-options" role="radiogroup" aria-label="${typeof t === 'function' ? t('mediaHistoryCategoryLabel', 'Categoria') : 'Categoria'}">
                            <button class="edit-category-option ${pendingMediaHistoryCategory === 'auto' ? 'active' : ''}" id="editCategoryAutoBtn" aria-description="${escapeHtml(t('mediaHistoryCategoryAutoHint'))}" type="button" role="radio" aria-checked="${pendingMediaHistoryCategory === 'auto'}" data-media-history-category="auto" tabindex="0">
                                <strong>${typeof t === 'function' ? t('mediaHistoryCategoryAuto', 'Automático') : 'Automático'}</strong>
                            </button>
                            <button class="edit-category-option ${pendingMediaHistoryCategory === 'music' ? 'active' : ''}" id="editCategoryMusicBtn" aria-description="${escapeHtml(t('mediaHistoryCategoryMusicHint'))}" type="button" role="radio" aria-checked="${pendingMediaHistoryCategory === 'music'}" data-media-history-category="music" tabindex="0">
                                <strong>${typeof t === 'function' ? t('mediaHistoryCategoryMusic', 'Música') : 'Música'}</strong>
                            </button>
                            <button class="edit-category-option ${pendingMediaHistoryCategory === 'video-live' ? 'active' : ''}" id="editCategoryVideoLiveBtn" aria-description="${escapeHtml(t('mediaHistoryCategoryVideoLiveHint'))}" type="button" role="radio" aria-checked="${pendingMediaHistoryCategory === 'video-live'}" data-media-history-category="video-live" tabindex="0">
                                <strong>${typeof t === 'function' ? t('mediaHistoryCategoryVideoLive', 'Vídeos / Live') : 'Vídeos / Live'}</strong>
                            </button>
                            <button class="edit-category-option ${pendingMediaHistoryCategory === 'film-series' ? 'active' : ''}" id="editCategoryFilmSeriesBtn" aria-description="${escapeHtml(t('mediaHistoryCategoryFilmSeriesHint'))}" type="button" role="radio" aria-checked="${pendingMediaHistoryCategory === 'film-series'}" data-media-history-category="film-series" tabindex="0">
                                <strong>${typeof t === 'function' ? t('mediaHistoryCategoryFilmSeries', 'Filmes e séries') : 'Filmes e séries'}</strong>
                            </button>
                            <button class="edit-category-option ${pendingMediaHistoryCategory === 'disabled' ? 'active' : ''}" id="editCategoryDisabledBtn" aria-description="${escapeHtml(t('mediaHistoryCategoryDisabledHint'))}" type="button" role="radio" aria-checked="${pendingMediaHistoryCategory === 'disabled'}" data-media-history-category="disabled" tabindex="0">
                                <strong>${typeof t === 'function' ? t('mediaHistoryCategoryDisabled', 'Desativar histórico') : 'Desativar histórico'}</strong>
                            </button>
                        </div>
                    </div>` : ''}
                    <div class="edit-modal-field" role="group" aria-labelledby="editImagesLabel">
                        <span class="edit-modal-label" id="editImagesLabel">${t('editImages')}</span>
                        <div class="edit-artwork-actions">
                            <button class="edit-artwork-btn" id="editArtworkSteamGridBtn" type="button">${libraryIcon('search')}${t('artworkInternet')}</button>
                            <button class="edit-artwork-btn" id="editArtworkLocalBtn" type="button">${libraryIcon('image')}${t('editLocalFile')}</button>
                        </div>
                    </div>
                    ${trailerHtml}
                    ${mediaExtras}
                    ${isStoreCard ? `
                    <div class="edit-modal-field">
                        <label class="edit-toggle-row" id="editStoreToggle" tabindex="0">
                            <span class="edit-toggle-switch">
                                <input type="checkbox" id="editStoreAutoAdd" aria-description="${escapeHtml(t('editStoreAutoAddHint'))}" tabindex="-1" ${storeAutoAdd ? 'checked' : ''} />
                                <span class="edit-toggle-slider"></span>
                            </span>
                            <span class="edit-toggle-label">${typeof t === 'function' ? t('editStoreAutoAddLabel', 'Adicionar jogos automaticamente') : 'Adicionar jogos automaticamente'}</span>
                        </label>
                    </div>` : ''}
                </div>
                <div class="edit-modal-actions">
                    <button class="modal-btn cancel" id="editCancelBtn">${typeof t === 'function' ? t('editModalCancel', 'Cancelar') : 'Cancelar'}</button>
                    <button class="modal-btn primary" id="editSaveBtn" hidden>${typeof t === 'function' ? t('editModalSave', 'Salvar') : 'Salvar'}</button>
                </div>  
            </div>
        `;
        document.body.appendChild(overlay);

        const input = overlay.querySelector('#editNameInput');
        input.value = currentName;
        const commandInput = overlay.querySelector('#editLaunchCommandInput');
        if (commandInput) commandInput.value = currentLaunchTarget;
        if (isStoreCard) {
            input.disabled = true;
            const toggle = overlay.querySelector('#editStoreToggle');
            toggle.querySelector('input').addEventListener('change', () => toggle.focus({ preventScroll: true }));
        }

        // Keep the controller in the same column as rows appear or disappear.
        const rowSelectors = [
            '#editNameInput',
            '#editLaunchCommandInput, #editBrowseLaunchCommandBtn',
            '#editCategoryAutoBtn, #editCategoryMusicBtn',
            '#editCategoryVideoLiveBtn, #editCategoryFilmSeriesBtn',
            '#editCategoryDisabledBtn',
            '#editArtworkSteamGridBtn, #editArtworkLocalBtn',
            '.edit-trailer-actions button',
            '#editTrailerUrlInput',
            '.edit-shortcuts-grid button, .edit-toggle-row',
            '.edit-modal-actions button'
        ];
        const rows = rowSelectors.map(selector => Array.from(overlay.querySelectorAll(selector))).filter(row => row.length);
        const linkRows = () => {
            const visible = rows.map(row => row.filter(el => !el.disabled && !el.closest('[hidden]'))).filter(row => row.length);
            const at = (row, col) => row?.[Math.min(col, row.length - 1)];
            visible.forEach((row, index) => row.forEach((el, col) => {
                const setTarget = (key, target) => el.dataset[key] = '#' + (target || el).id;
                setTarget('navLeft', row[col - 1]);
                setTarget('navRight', row[col + 1]);
                setTarget('navUp', el.id === 'editTrailerUrlInput' ? overlay.querySelector('#editTrailerUrlBtn') : at(visible[index - 1], col));
                setTarget('navDown', at(visible[index + 1], col));
            }));
        };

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
            linkRows();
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
            overlay.querySelector('#editCancelBtn').textContent = dirty ? t('editModalCancel') : t('btnBackLabel');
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
            if (ownsSession() && !_restoreCtxReturnFocus(card, returnKey) && !window.isNavMenuOpen)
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
        const trailerUrlRow = overlay.querySelector('#editTrailerUrlRow');
        const trailerUrlInput = overlay.querySelector('#editTrailerUrlInput');
        const trailerRemoveBtn = overlay.querySelector('#editTrailerRemoveBtn');
        const trailerUrlBtn = overlay.querySelector('#editTrailerUrlBtn');
        const showTrailerUrl = visible => {
            if (!trailerUrlRow) return;
            trailerUrlRow.hidden = !visible;
            trailerUrlBtn.setAttribute('aria-expanded', String(visible));
            linkRows();
        };
        const trailerDisplayName = source => {
            if (!source) return t('editNoTrailer');
            if (pendingTrailerType === 'local') {
                if (source.startsWith('https://data.local/')) return t('editLocalFile');
                try { return decodeURIComponent(source.split(/[\\/]/).pop() || t('editLocalFile')); }
                catch { return t('editLocalFile'); }
            }
            try { return new URL(source).hostname.replace(/^www\./, ''); }
            catch { return t('editTrailerLink'); }
        };
        const refreshTrailerSummary = () => {
            if (!trailerStatus) return;
            trailerStatus.textContent = trailerDisplayName(pendingTrailerSource);
            trailerRemoveBtn.hidden = !pendingTrailerSource;
            refreshSaveState();
        };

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
            if (!isGame || !path || !ownsSession() || !document.body.contains(overlay)) return;
            pendingTrailerSource = path;
            pendingTrailerType = 'local';
            if (trailerUrlInput) trailerUrlInput.value = '';
            showTrailerUrl(false);
            trailerUrlInput.classList.remove('error');
            refreshTrailerSummary();
            overlay.querySelector('#editTrailerLocalBtn')?.focus();
        };

        window._editTrailerBrowserUrlResult = url => {
            if (!isGame || !url || !ownsSession() || !document.body.contains(overlay)) return;
            pendingTrailerSource = url;
            pendingTrailerType = 'url';
            if (trailerUrlInput) trailerUrlInput.value = url;
            showTrailerUrl(false);
            trailerUrlInput.classList.remove('error');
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

        trailerUrlBtn?.addEventListener('click', () => {
            showTrailerUrl(trailerUrlRow.hidden);
            if (trailerUrlRow.hidden) return;
            if (pendingTrailerType !== 'local') trailerUrlInput.value = pendingTrailerSource;
            trailerUrlInput.focus();
        });

        trailerUrlInput?.addEventListener('input', () => {
            trailerUrlInput.classList.remove('error');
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
            showTrailerUrl(false);
            trailerUrlInput.classList.remove('error');
            refreshTrailerSummary();
            trailerUrlBtn.focus();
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
                    showTrailerUrl(true);
                    trailerUrlInput.value = pendingTrailerSource;
                    trailerUrlInput.classList.add('error');
                    trailerUrlInput.focus();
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

            if (e.key === 'Escape') {
                e.preventDefault();
                doClose();
            }
        });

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

