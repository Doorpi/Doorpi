    function _renderSettingsSharing(body, drafts = new Map()) {
        if (!document.getElementById('nav-sharing-v2-styles')) {
            const s = document.createElement('style');
            s.id = 'nav-sharing-v2-styles';
            s.textContent = __doorpiCss("injected-styles/nav-menu/nav-sharing-v2-styles.css");
            document.head.appendChild(s);
        }

        if (!Array.isArray(window._doorpiUsers) || window._doorpiUsers.length === 0) {
            if (typeof postToHost === 'function') postToHost({ action: 'requestUsersData' });
        }

        const profileId = () => window._doorpiCurrentUserId || _userId(_menuData.user) || _userId(window._doorpiProfile) || _menuDataUserId || '';
        const currentUserId = profileId();
        const users = (window._doorpiUsers || []).filter(u => _userId(u));
        const shareUsers = users.filter(u => !_sameId(_userId(u), currentUserId));
        const apps = (_menuData.media || []).filter(app => _isWebAccountApp(app));
        const isAdmin = !!window._doorpiIsAdmin || !!(window._doorpiProfile?.IsAdmin || window._doorpiProfile?.isAdmin);
        const tabs = isAdmin
            ? [
                { id: 'apps', label: _t('sharingTabApps', 'Aplicativos') },
                { id: 'stores', label: _t('sharingTabStores', 'Lojas') }
            ]
            : [{ id: 'apps', label: _t('sharingTabApps', 'Aplicativos') }];
        if (!tabs.some(tab => tab.id === _sharingSubView)) _sharingSubView = 'apps';

        const betaStores = [
            { id: 'Steam', name: 'Steam', steam: true },
            { id: 'Epic', name: 'Epic Games' },
            { id: 'GOG', name: 'GOG' },
            { id: 'Riot', name: 'Riot Games' },
            { id: 'Xbox', name: 'Xbox' }
        ];
        const storeKey = id => String(id || '').trim().toLowerCase();
        const isStoreBlocked = id => Array.from(window._adminBlockedStoreIds || []).some(value => storeKey(value) === storeKey(id));
        const storeStatus = (store) => {
            const blocked = isStoreBlocked(store.id);
            if (store.steam && window._steamForceAccountSelection) {
                return blocked ? _t('storePolicyStatusPrivateSteam', 'Privada + seletor') : _t('storePolicyStatusSteam', 'Seletor Steam');
            }
            return blocked ? _t('storePolicyStatusPrivate', 'Privada') : _t('storePolicyStatusOpen', 'Liberada');
        };

        let selectedAppId = _sharingFocusAppId || _appId(apps[0]) || '';
        let selectedApp = apps.find(app => _sameId(_appId(app), selectedAppId)) || apps[0] || null;
        if (selectedApp) selectedAppId = _appId(selectedApp);
        let selectedStore = betaStores.find(store => _sameId(store.id, _sharingFocusStoreId)) || betaStores[0];
        _sharingFocusStoreId = selectedStore?.id || 'Steam';

        const sharedIdsOf = (app) => {
            const ids = Array.isArray(app?.SharedWithUserIds || app?.sharedWithUserIds)
                ? (app.SharedWithUserIds || app.sharedWithUserIds)
                : [];
            const legacy = app?.SharedWithUserId || app?.sharedWithUserId || '';
            return [...ids, legacy].filter(Boolean).filter(id => !_sameId(id, currentUserId));
        };
        let draftMode, draftUsers;
        function loadDraft() {
            const draft = drafts.get(selectedAppId);
            draftMode = draft?.mode || selectedApp?.ShareMode || selectedApp?.shareMode || 'private';
            const ids = draft ? Array.from(draft.users) : sharedIdsOf(selectedApp);
            draftUsers = new Set(users.length
                ? shareUsers.map(_userId).filter(id => ids.some(value => _sameId(value, id)))
                : ids);
        }
        loadDraft();

        const appStatus = (app) => {
            if (app.IsSharedFromOtherUser || app.isSharedFromOtherUser)
                return app.SharedFromUserName || app.sharedFromName || _t('sharedFromOther', 'Compartilhado');
            const mode = app.ShareMode || app.shareMode || 'private';
            if (mode === 'all') return _t('shareModeAll', 'Publico');
            if (mode === 'user') {
                const names = app.SharedWithUserNames || app.sharedWithUserNames || [];
                return names.length ? names.join(', ') : _t('shareModeUser', 'Usuarios');
            }
            return _t('shareModePrivate', 'Separado');
        };
        const userAvatar = u => {
            const photo = u.PhotoBase64 || u.photoBase64;
            return photo ? `<img alt="" src="${_esc(window._doorpiUserPhotoSrc?.(photo) || 'data:image/png;base64,' + photo)}">`
                : _esc((_userName(u) || '?').charAt(0).toUpperCase());
        };

        // Use the same artwork as the library, including custom apps and manifest icons.
        const storeArt = (store, kind) => `native-assets/stores/${store.id.toLowerCase()}/${kind}.png`;
        const appLogo = app => app.LogoStaticImage || app.logoStaticImage || app.LogoImage || app.logoImage || '';
        const appArt = app => _restingGridSrc(app, 'media') || app.gridStaticImage || app.gridImage
            || appLogo(app) || (app.IconBase64 ? 'data:image/png;base64,' + app.IconBase64 : '');
        const heading = (name, logo, text) => `
            <div class="nav-sharing-heading">
                <h3 class="nav-sharing-title">${_esc(name)}</h3>
                ${logo ? `<img class="nav-sharing-logo" src="${_esc(logo)}" alt="">` : ''}
            </div>
            <p class="nav-sharing-sub">${_esc(text)}</p>`;
        const rowHtml = (type, id, name, status, image, active) => `
            <button class="nav-sharing-app ${active ? 'active' : ''}" data-${type}-id="${_esc(id)}" aria-current="${active}" tabindex="-1">
                <span class="nav-sharing-art" aria-hidden="true">
                    <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.5">
                        <circle cx="12" cy="12" r="9"/><ellipse cx="12" cy="12" rx="4" ry="9"/><path d="M3 12h18"/>
                    </svg>
                    ${image ? `<img alt="" loading="lazy" src="${_esc(image)}">` : ''}
                </span>
                <span class="nav-sharing-label"><strong>${_esc(name)}</strong><small>${_esc(status)}</small></span>
            </button>`;
        const listHtml = _sharingSubView === 'stores'
            ? betaStores.map(store => rowHtml('store', store.id, store.name, storeStatus(store),
                storeArt(store, 'grid'), store === selectedStore)).join('')
            : apps.map(app => rowHtml('app', _appId(app), _appName(app), appStatus(app),
                appArt(app), app === selectedApp)).join('');

        body.innerHTML = `
            <div class="nav-settings-subheader">
                <button class="nav-back-btn" id="setBackSharing" tabindex="-1">‹ ${_t('hintBack', 'Voltar')}</button>
                <h2>${_t('accountSharingLabel', 'Compartilhamento de conta')}</h2>
            </div>
            <div class="nav-sharing-tabs">
                ${tabs.map(tab => `<button class="nav-sharing-tab ${tab.id === _sharingSubView ? 'active' : ''}" aria-pressed="${tab.id === _sharingSubView}" data-sharing-tab="${tab.id}" tabindex="-1">${tab.label}</button>`).join('')}
            </div>
            <div class="nav-sharing-layout" ${listHtml ? '' : 'hidden'}>
                <div class="nav-sharing-apps" id="navSharingApps">${listHtml}</div>
                <div class="nav-sharing-panel" id="navSharingPanel"></div>
            </div>
            ${listHtml ? '' : `<p class="nav-sharing-sub">${_t('navNoMedia', 'Nenhum app configurado')}</p>`}`;

        const panel = body.querySelector('#navSharingPanel');

        body.querySelector('.nav-sharing-layout').addEventListener('error', event => {
            const img = event.target;
            if (!img.matches('img')) return;
            const row = img.closest('[data-app-id]');
            const app = row && apps.find(item => _sameId(_appId(item), row.dataset.appId));
            const logo = app && appLogo(app);
            if (logo && img.getAttribute('src') !== logo) img.src = logo;
            else img.remove();
        }, true);

        const renderAppsPanel = () => {
            if (!selectedApp) return;
            const appName = _appName(selectedApp);
            const sharedFrom = selectedApp.SharedFromUserName || selectedApp.sharedFromName || '';
            const locked = !!(selectedApp.IsSharedFromOtherUser || selectedApp.isSharedFromOtherUser);
            const statusText = () => {
                if (locked) return _t('sharedByInfo', `Compartilhado por ${sharedFrom}.`, sharedFrom || _t('defaultOtherUser', 'outro usuário'));
                if (draftMode === 'all') return _t('shareStatusAll', 'Este app está público para todos os usuários atuais e futuros.');
                if (draftMode !== 'user') return _t('shareStatusPrivate', 'Este app usa uma conta separada para cada usuário.');
                const names = shareUsers.filter(user => draftUsers.has(_userId(user))).map(_userName).join(', ');
                return names ? _t('shareStatusUser', `Compartilhado com ${names}.`, names)
                    : _t('shareStatusUserEmpty', 'Escolha um ou mais usuários.');
            };

            panel.innerHTML = `
                <div class="nav-sharing-scroll">
                    ${heading(appName, appLogo(selectedApp), statusText())}
                    ${locked ? '' : `
                    <div class="nav-sharing-modes">
                        <button class="nav-sharing-mode" data-mode="private" tabindex="-1">${_t('shareModePrivate', 'Separado por usuário')}</button>
                        <button class="nav-sharing-mode" data-mode="user" tabindex="-1">${_t('shareModeUser', 'Usuarios especificos')}</button>
                        <button class="nav-sharing-mode" data-mode="all" tabindex="-1">${_t('shareModeAll', 'Publico')}</button>
                    </div>
                    <div class="nav-sharing-users">
                        ${shareUsers.map(u => `
                            <button class="nav-sharing-user" role="checkbox" data-user-id="${_esc(_userId(u))}" tabindex="-1">
                                <span class="nav-sharing-avatar" aria-hidden="true">${userAvatar(u)}</span>
                                <span>${_esc(_userName(u))}</span>
                            </button>`).join('') || `<p class="nav-sharing-sub">${_t('sharingNoUsers', 'Nenhum outro perfil disponível.')}</p>`}
                    </div>`}
                </div>
                ${locked ? '' : `
                    <div class="nav-sharing-footer">
                        <div class="nav-sharing-note" role="status" id="navSharingNote"></div>
                        <button class="nav-sharing-save" id="navSharingSave" tabindex="-1">${_t('editModalSave', 'Salvar')}</button>
                    </div>`}`;

            if (locked) return;
            const note = panel.querySelector('#navSharingNote');
            const syncDraft = () => {
                panel.querySelector('.nav-sharing-scroll > .nav-sharing-sub').textContent = statusText();
                const saved = sharedIdsOf(selectedApp);
                const dirty = draftMode !== (selectedApp.ShareMode || selectedApp.shareMode || 'private')
                    || (draftMode === 'user' && (new Set(saved).size !== draftUsers.size || saved.some(id => !Array.from(draftUsers).some(uid => _sameId(uid, id)))));
                if (dirty) drafts.set(selectedAppId, { mode: draftMode, users: draftUsers });
                else drafts.delete(selectedAppId);
                clearTimeout(note._clearTimer);
                note.textContent = dirty ? _t('sharingPending', 'Alterações não salvas') : '';
                panel.querySelectorAll('.nav-sharing-mode').forEach(btn => {
                    const active = btn.dataset.mode === draftMode;
                    btn.classList.toggle('active', active);
                    btn.setAttribute('aria-pressed', String(active));
                });
                panel.querySelector('.nav-sharing-users').hidden = draftMode !== 'user';
                panel.querySelectorAll('.nav-sharing-user').forEach(btn => {
                    const selected = Array.from(draftUsers).some(id => _sameId(id, btn.dataset.userId));
                    btn.setAttribute('aria-checked', String(selected));
                });
                panel.querySelector('#navSharingSave').disabled = draftMode === 'user' && !draftUsers.size;
            };
            syncDraft();
            panel.querySelectorAll('.nav-sharing-mode, .nav-sharing-user').forEach(btn => {
                btn.addEventListener('click', () => {
                    if (btn.dataset.mode) draftMode = btn.dataset.mode;
                    else {
                        const id = btn.dataset.userId;
                        const existing = Array.from(draftUsers).find(value => _sameId(value, id));
                        if (existing) draftUsers.delete(existing);
                        else draftUsers.add(id);
                    }
                    syncDraft();
                    refreshSharingFocus(btn);
                });
            });
            panel.querySelector('#navSharingSave')?.addEventListener('click', () => {
                if (!selectedApp) return;
                const ids = draftMode === 'user' ? Array.from(draftUsers) : [];
                if (draftMode === 'user' && ids.length === 0) return;
                selectedApp.ShareMode = draftMode;
                selectedApp.shareMode = draftMode;
                selectedApp.SharedWithUserId = selectedApp.sharedWithUserId = '';
                selectedApp.SharedWithUserIds = ids;
                selectedApp.sharedWithUserIds = ids;
                selectedApp.SharedWithUserNames = ids.map(id => _userName(users.find(u => _sameId(_userId(u), id)))).filter(Boolean);
                selectedApp.sharedWithUserNames = selectedApp.SharedWithUserNames;
                if (typeof postToHost === 'function') {
                    window._doorpiSuppressSharingRefreshUntil = Date.now() + 1200;
                    postToHost({ action: 'updateAppSharing', appId: selectedAppId, shareMode: draftMode, sharedWithUserIds: ids });
                }
                const activeRow = Array.from(body.querySelectorAll('.nav-sharing-app'))
                    .find(btn => _sameId(btn.dataset.appId, selectedAppId));
                const statusEl = activeRow?.querySelector('small');
                if (statusEl) statusEl.textContent = appStatus(selectedApp);
                syncDraft();
                note.textContent = _t('navSharingSaved', 'Compartilhamento salvo.');
                note._clearTimer = setTimeout(() => { note.textContent = ''; }, 2200);
                refreshSharingFocus(panel.querySelector('#navSharingSave'));
            });
        };

        const renderStoresPanel = () => {
            if (!panel || !selectedStore) return;
            const blocked = isStoreBlocked(selectedStore.id);
            const forceSteam = selectedStore.steam && !!window._steamForceAccountSelection;
            panel.innerHTML = `
                <div class="nav-sharing-scroll">
                ${heading(selectedStore.name, storeArt(selectedStore, 'logo'),
                    _t('storePolicyDesc', 'Controle quais lojas podem ser usadas por outras contas deste Doorpi.'))}
                <div class="nav-sharing-panel-actions">
                    <button class="nav-sharing-toggle ${blocked ? 'active' : ''}" data-policy="blocked" data-store-id="${_esc(selectedStore.id)}" role="switch" aria-checked="${blocked ? 'true' : 'false'}" tabindex="-1">
                        <span class="nav-sharing-switch" aria-hidden="true"></span>
                        <span class="nav-sharing-toggle-copy">
                            <strong>${_t('storeAdminBlockToggle', 'Privar loja para outras contas')}</strong>
                            <span>${_t('storePolicyPrivateDesc', 'Impede abrir a loja e iniciar jogos dela em outros perfis.')}</span>
                        </span>
                    </button>
                    ${selectedStore.steam ? `
                    <button class="nav-sharing-toggle ${forceSteam ? 'active' : ''}" data-policy="steam-account" data-store-id="Steam" role="switch" aria-checked="${forceSteam ? 'true' : 'false'}" tabindex="-1">
                        <span class="nav-sharing-switch" aria-hidden="true"></span>
                        <span class="nav-sharing-toggle-copy">
                            <strong>${_t('steamForceAccountSelection', 'Forçar seleção de usuário Steam')}</strong>
                            <span>${_t('steamForceAccountSelectionDesc', 'Fecha e reabre a Steam antes de iniciar jogos para exibir o seletor de usuário.')}</span>
                        </span>
                    </button>` : ''}
                </div></div>`;

            panel.querySelectorAll('.nav-sharing-toggle').forEach(btn => {
                btn.addEventListener('click', () => {
                    const storeId = btn.dataset.storeId || '';
                    const policy = btn.dataset.policy || '';
                    const next = btn.getAttribute('aria-checked') !== 'true';
                    btn.setAttribute('aria-checked', String(next));
                    btn.classList.toggle('active', next);

                    if (policy === 'blocked') {
                        window._adminBlockedStoreIds = window._adminBlockedStoreIds instanceof Set
                            ? window._adminBlockedStoreIds
                            : new Set(Array.isArray(window._adminBlockedStoreIds) ? window._adminBlockedStoreIds : []);
                        if (next) window._adminBlockedStoreIds.add(storeId);
                        else for (const id of window._adminBlockedStoreIds) {
                            if (storeKey(id) === storeKey(storeId)) window._adminBlockedStoreIds.delete(id);
                        }
                        window.AppStore?.mutations?.patchItem?.('stores', storeId, { adminStoreBlocked: next });
                        postToHost?.({ action: 'setAdminStorePolicy', storeId, blockedForNonAdmins: next });
                    } else if (policy === 'steam-account') {
                        window._steamForceAccountSelection = next;
                        window.AppStore?.mutations?.patchItem?.('stores', 'Steam', { steamForceAccountSelection: next });
                        postToHost?.({ action: 'setAdminStorePolicy', storeId: 'Steam', steamForceAccountSelection: next });
                    }

                    const row = body.querySelector(`.nav-sharing-app[data-store-id="${CSS.escape(storeId)}"] small`);
                    const updatedStore = betaStores.find(store => _sameId(store.id, storeId));
                    if (row && updatedStore) row.textContent = storeStatus(updatedStore);
                    refreshSharingFocus(btn);
                });
            });
        };

        const renderActivePanel = () => {
            if (_sharingSubView === 'stores') renderStoresPanel();
            else renderAppsPanel();
        };

        const selectRow = row => {
            if (row.classList.contains('active')) return;
            const previous = body.querySelector('.nav-sharing-app.active');
            previous?.classList.remove('active');
            previous?.setAttribute('aria-current', 'false');
            row.classList.add('active');
            row.setAttribute('aria-current', 'true');
            if (_sharingSubView === 'stores') {
                selectedStore = betaStores.find(store => _sameId(store.id, row.dataset.storeId));
                _sharingFocusStoreId = selectedStore.id;
            } else {
                selectedApp = apps.find(app => _sameId(_appId(app), row.dataset.appId));
                selectedAppId = _sharingFocusAppId = _appId(selectedApp);
                loadDraft();
            }
            renderActivePanel();
            refreshSharingFocus();
        };

        function refreshSharingFocus(target) {
            _contentItems = [
                body.querySelector('#setBackSharing'),
                ...Array.from(body.querySelectorAll('.nav-sharing-tab')),
                ...Array.from(body.querySelectorAll('.nav-sharing-app')),
                ...Array.from(body.querySelectorAll('.nav-sharing-mode, .nav-sharing-user, .nav-sharing-save, .nav-sharing-toggle')).filter(el => !el.disabled && el.offsetParent !== null)
            ].filter(Boolean);
            _contentItems.forEach((el, idx) => {
                // Crossing the list with the pointer must not switch the app being edited.
                if (el.classList.contains('nav-sharing-app')) return;
                el.onmousemove = event => {
                    if ((!event.movementX && !event.movementY) || (!_topbarFocus && _contentIdx === idx)) return;
                    _topbarFocus = false;
                    _contentIdx = idx;
                    _updateContentFocus();
                };
            });
            if (target && _contentItems.includes(target)) {
                _topbarFocus = false;
                _contentIdx = _contentItems.indexOf(target);
                _updateContentFocus();
            }
        }

        body.querySelector('#setBackSharing')?.addEventListener('click', () => {
            _settingsSubView = 'accountHub';
            _contentIdx = 2;
            _renderContent('settings');
            _updateContentFocus();
        });
        body.querySelectorAll('.nav-sharing-tab').forEach(btn => {
            btn.addEventListener('click', () => {
                _sharingSubView = btn.dataset.sharingTab || 'apps';
                _renderSettingsSharing(body, drafts);
                _updateContentFocus();
            });
        });
        body.querySelectorAll('.nav-sharing-app').forEach(btn => {
            btn.addEventListener('focus', () => selectRow(btn));
            btn.addEventListener('click', () => {
                selectRow(btn);
                refreshSharingFocus(panel.querySelector('.nav-sharing-mode.active, .nav-sharing-toggle') || btn);
            });
        });

        window._doorpiUsersDataReady = () => {
            if (_settingsSubView === 'sharing' && window.isNavMenuOpen) {
                if (Date.now() < (window._doorpiSuppressSharingRefreshUntil || 0)) return;
                const sameProfile = _sameId(profileId(), currentUserId);
                const focused = document.activeElement;
                const field = sameProfile && panel.contains(focused)
                    ? ['data-mode', 'data-user-id', 'data-policy', 'id'].find(attr => focused.hasAttribute(attr))
                    : null;
                _renderSettingsSharing(body, sameProfile ? drafts : new Map());
                if (field) {
                    const target = body.querySelector(`#navSharingPanel [${field}="${CSS.escape(focused.getAttribute(field))}"]`);
                    if (_contentItems.includes(target)) _contentIdx = _contentItems.indexOf(target);
                }
                _updateContentFocus();
            }
        };

        renderActivePanel();
        refreshSharingFocus();
        const focused = body.querySelector('.nav-sharing-app.active') || body.querySelector('.nav-sharing-tab.active');
        const idx = _contentItems.indexOf(focused);
        _contentIdx = idx >= 0 ? idx : 0;
    }

