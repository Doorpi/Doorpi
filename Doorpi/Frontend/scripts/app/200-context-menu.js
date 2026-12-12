    /* ── Menu de Contexto & Outros ── */
    // ══════════════════════════════════════════════════════════════════════════
    // Context Menu
    // ══════════════════════════════════════════════════════════════════════════

    // Shared by the library menu and the editor. The button text provides the accessible name.
    const libraryIcons = {
        play: '<path d="M7 4.5v15L19 12Z" fill="currentColor"/>',
        stop: '<rect x="5" y="5" width="14" height="14" rx="2"/>',
        edit: '<path d="m4 16 12-12a2.8 2.8 0 0 1 4 4L8 20l-5 1zM14 6l4 4"/>',
        saves: '<path d="M4 3h12l5 5v12a1 1 0 0 1-1 1H4a1 1 0 0 1-1-1V4a1 1 0 0 1 1-1ZM7 3v6h8V3M7 21v-8h10v8"/>',
        remove: '<circle cx="12" cy="12" r="9"/><path d="M8 12h8"/>',
        trash: '<path d="M3 6h18M9 6V3h6v3M6 6l1 15h10l1-15m-8 4v7m4-7v7"/>',
        share: '<circle cx="6" cy="12" r="3"/><circle cx="18" cy="5" r="3"/><circle cx="18" cy="19" r="3"/><path d="m8.6 10.5 6.8-4m-6.8 7 6.8 4"/>',
        extensions: '<path d="M4 6h5a3 3 0 1 1 6 0h4v5a3 3 0 1 1 0 6v4h-5a3 3 0 1 0-6 0H4v-5a3 3 0 1 0 0-6Z"/>',
        folder: '<path d="M3 7V5h7l2 2h9v12H3ZM3 10h18"/>',
        image: '<rect x="3" y="4" width="18" height="16" rx="2"/><circle cx="9" cy="9" r="1.5"/><path d="m4 18 5-5 3 3 4-5 5 6"/>',
        search: '<circle cx="10.5" cy="10.5" r="7"/><path d="m16 16 5 5"/>',
        link: '<path d="m10 14 4-4m-3-3 3-3a4.3 4.3 0 0 1 6 6l-3 3m-4 4-3 3a4.3 4.3 0 0 1-6-6l3-3"/>',
        back: '<path d="M20 12H4m7-7-7 7 7 7"/>',
        controls: '<path d="M8 6h8q4 0 5 5l1 6c.4 3-2.5 4-4 2l-3-4H9l-3 4c-1.5 2-4.4 1-4-2l1-6q1-5 5-5ZM6 11h4m-2-2v4m7-2h.1M18 9h.1"/>',
        bluetooth: '<path d="m5 6 13 11-6 5V2l6 5L5 18"/>'
    };
    const libraryIcon = name => `<svg class="library-action-icon" aria-hidden="true" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round">${libraryIcons[name]}</svg>`;

    const _ctxMenu = (() => {
        const el = document.createElement('div');
        el.className = 'context-menu';
        el.setAttribute('role', 'menu');
        el.setAttribute('aria-labelledby', 'ctxGameName');
        el.innerHTML = `
            <div class="ctx-game-name" id="ctxGameName"></div>
            <button class="ctx-item ctx-primary-action" id="ctxRuntimeAction" role="menuitem">
                <span class="ctx-icon"></span> <span id="ctxRuntimeActionText">${t('ctxStart')}</span>
            </button>
            <button class="ctx-item ctx-toggle-item" id="ctxStoreGamepadControl" role="menuitem">
                <span id="ctxStoreGamepadControlText">${t('storeDisableGamepadControl')}</span> <span class="ctx-icon"></span>
            </button>
            <button class="ctx-item ctx-toggle-item" id="ctxStoreAutoAdd" role="menuitem">
                <span id="ctxStoreAutoAddText">${t('storeAutoAddQuickToggle')}</span> <span class="ctx-icon"></span>
            </button>
            <button class="ctx-item" id="ctxEdit" role="menuitem">
                <span class="ctx-icon"></span><span data-i18n="ctxEditName">${t('ctxEditName')}</span>
            </button>
            <button class="ctx-item" id="ctxProfileSaves" role="menuitem">
                ${libraryIcon('saves')}<span data-i18n="profileSavesTitle">${t('profileSavesTitle')}</span>
            </button>
            <button class="ctx-item" id="ctxControls" role="menuitem">
                ${libraryIcon('controls')}<span data-i18n="controlsSettingsTitle">${t('controlsSettingsTitle')}</span>
            </button>
            <button class="ctx-item" id="ctxSharing" role="menuitem">
                ${libraryIcon('share')}<span data-i18n="navSetSharing">${t('navSetSharing')}</span>
            </button>
            <button class="ctx-item" id="ctxExtensions" role="menuitem">
                ${libraryIcon('extensions')}<span data-i18n="navSetExt">${t('navSetExt')}</span>
                <span class="update-dot" hidden></span>
            </button>
            <div class="ctx-separator"></div>
            <button class="ctx-item ctx-danger" id="ctxDelete" role="menuitem">
                ${libraryIcon('remove')} <span data-i18n="ctxRemoveGame">${t('ctxRemoveGame')}</span>
            </button>
            <button class="ctx-item ctx-danger" id="ctxDeleteMediaPermanent" role="menuitem">
                ${libraryIcon('trash')} <span>${t('mediaHistoryDeletePermanent')}</span>
            </button>
            <div class="ctx-separator" id="ctxScreenshotSeparator"></div>
            <button class="ctx-item" id="ctxScreenshotShareX" role="menuitem" style="display:none">
                ${libraryIcon('share')} <span>${t('screenshotShareToX')}</span>
            </button>
            <button class="ctx-item" id="ctxScreenshotMove" role="menuitem" style="display:none">
                ${libraryIcon('folder')} <span>${t('screenshotMoveToFolder')}</span>
            </button>
            <button class="ctx-item ctx-danger" id="ctxScreenshotDelete" role="menuitem" style="display:none">
                ${libraryIcon('trash')} <span>${t('screenshotDelete')}</span>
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
        _ctxMenu.inert = false;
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
        _ctxMenu.inert = true;
        cancel.focus();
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
            const delta = ['ArrowLeft', 'ArrowUp'].includes(event.key) ? -1 : 1;
            buttons[Math.max(0, Math.min(buttons.length - 1, current + delta))]?.focus();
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
        if (_ctxCard !== card) _ctxCard?.classList.remove('ctx-active');
        _ctxCard = card;
        _ctxReturnKey = _getCtxReturnKey(card);
        _ctxCard.classList.add('ctx-active');


        _ctxMenu.querySelector('#ctxProfileSaves span').textContent = t('profileSavesTitle');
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
        ctxEditBtn.querySelector('.ctx-icon').innerHTML = libraryIcon(isHistoryCard ? 'image' : 'edit');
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
            ctxRuntimeBtn.querySelector('.ctx-icon').innerHTML = libraryIcon(isBluetoothDeviceCard ? 'bluetooth' : isRunning ? 'stop' : 'play');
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

        const ctxExtensionsBtn = _ctxMenu.querySelector('#ctxExtensions');
        const badge = ctxExtensionsBtn.querySelector('.update-dot');
        badge.hidden = !updateCount;
        badge.textContent = updateCount ? String(updateCount) : '';

        let ctxCloseBtn = _ctxMenu.querySelector('#ctxClose');
        if (!ctxCloseBtn) {
            ctxCloseBtn = document.createElement('button');
            ctxCloseBtn.className = 'ctx-item';
            ctxCloseBtn.id = 'ctxClose';
            ctxCloseBtn.setAttribute('role', 'menuitem');
            ctxCloseBtn.innerHTML = `${libraryIcon('back')} <span>${t('btnBackLabel')}</span>`;
            ctxCloseBtn.addEventListener('click', _closeCtxMenu);
            _ctxMenu.appendChild(ctxCloseBtn);
        }

        ctxCloseBtn.lastElementChild.textContent = t('btnBackLabel');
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

        document.getElementById('ctxProfileSaves').style.display =
            card.dataset.gameId && !isStoreCard && !isScreenshot && !isHistoryCard && !card.dataset.appId ? 'flex' : 'none';
        // All rows must be visible before measuring the bottom and right edges.
        const controlsTarget = !isScreenshot && !isHistoryCard && !isMediaHistoryCard && !isBluetoothDeviceCard && !isGpuUpdaterCard
            && window.DoorpiControls?.contextTarget?.(card);
        _ctxMenu.querySelector('#ctxControls').style.display = controlsTarget ? 'flex' : 'none';
        _syncCtxMenuSeparators();
        _ctxMenu.style.display = 'flex';
        _ctxMenu.scrollTop = 0;
        _ctxMenu.inert = false;
        isCtxMenuOpen = true;
        const origin = card.getBoundingClientRect();
        const gap = Math.round(Math.min(innerWidth, innerHeight) * .035);
        const width = _ctxMenu.offsetWidth;
        const maxX = innerWidth - width - gap;
        // Leave the selected cover visible when opening near the right edge.
        const left = x > maxX && origin.left >= width + gap + 12 ? origin.left - width - 12 : x;
        _ctxMenu.style.left = Math.max(gap, Math.min(left, maxX)) + 'px';
        _ctxMenu.style.top = Math.max(gap, Math.min(y, innerHeight - _ctxMenu.offsetHeight - gap)) + 'px';
        _ctxMenu.classList.add('visible');
        _ctxMenu.querySelectorAll('.ctx-item').forEach(item => item.tabIndex = -1);
        getCtxMenuItems()[0]?.focus({ preventScroll: true });
    }

    _ctxMenu.addEventListener('keydown', event => {
        if (event.key !== 'Tab') return;
        event.preventDefault();
        event.stopPropagation();
        moveFocus(event.shiftKey ? 'UP' : 'DOWN');
    });

    function _closeCtxMenu(options = {}) {
        const restoreFocus = options.restoreFocus !== false;
        isCtxMenuOpen = false;
        _ctxMenu.classList.remove('visible');
        _ctxMenu.inert = true;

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
            _restoreCtxReturnFocus(card, key);
        }
    }

    window._ctxMenuOpen = _openCtxMenu;
    window._ctxMenuClose = _closeCtxMenu;

    document.addEventListener('mousedown', e => {
        if (isCtxMenuOpen && !_mediaPermanentDialog && !_ctxMenu.contains(e.target)) _closeCtxMenu();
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

    document.getElementById('ctxControls').addEventListener('click', () => {
        const target = window.DoorpiControls?.contextTarget?.(_ctxCard);
        _closeCtxMenu({ restoreFocus: false });
        if (target) window.DoorpiControls.open(target);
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


