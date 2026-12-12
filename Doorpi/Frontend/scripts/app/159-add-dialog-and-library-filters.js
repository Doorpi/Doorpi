    const _TAB_MAP = { 'apps': 0, 'media-apps': 1, 'stores': 2, 'emulators': 3, 'folders': 4 };
    const _VIEW_MAP = { 'apps': 'view-apps', 'media-apps': 'view-media-apps', 'stores': 'view-stores', 'emulators': 'view-emulators', 'folders': 'view-folders' };
    // Only an explicit tab change enters the content. Background refreshes restore their own target.
    function focusAddModalContent(tabId) {
        if (!isModalOpen) return false;
        const activeView = document.querySelector('.view-section.active')?.id;
        let target = null;

        if (tabId === 'apps' && activeView === 'view-apps') {
            target = document.querySelector('#appList .app-item:not(.already-added):not([hidden])');
            if (!target) {
                target = document.getElementById('gameNameSearch')
                    || document.querySelector('.filter-bar .filter-btn')
                    || document.querySelector('#view-apps .action-buttons button');
            }
        } else if (tabId === 'media-apps' && activeView === 'view-media-apps') {
            if (document.getElementById('subview-web')?.classList.contains('active')) {
                target = document.getElementById('webAppNameInput')
                    || document.getElementById('webAppUrlInput')
                    || document.querySelector('#mediaAppSubtabs .subtab.active');
            } else {
                target = document.querySelector('#appListMedia .app-item:not(.already-added):not([hidden])')
                    || document.getElementById('exeNameSearch')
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
        target.scrollIntoView?.({ behavior: 'instant', block: 'nearest', inline: 'nearest' });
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

    function switchTab(tabId) {
        document.querySelectorAll('.menu-tab').forEach((btn, i) => {
            const id = Object.keys(_TAB_MAP)[i];
            btn.classList.toggle('active', id === tabId);
            btn.setAttribute('aria-current', String(id === tabId));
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
        if (!focusAddModalContent(tabId)) {
            document.querySelector('#addGameContainer .menu-tab.active')?.focus({ preventScroll: true });
        }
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
    if (!isScanning && isModalOpen) {
        const list = document.querySelector('.view-section.active .app-scan-empty')?.parentElement;
        if (list) _renderEmptyInstalledAppsList(list);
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

    currentSourceFilter = currentSourceFilter.filter(key => keys.includes(key));
    if (!currentSourceFilter.length) currentSourceFilter = ['all'];

    let html = keys.map(k => {
        const isActive = currentSourceFilter.includes(k);
        const label = typeof t === 'function' ? t('filterLabels.' + k) : k;
        const count = sourceCount(k);
        return `
                <button class="filter-btn ${isActive ? 'active' : ''}" tabindex="0" aria-pressed="${isActive}" data-source="${escapeHtml(k)}" aria-label="${escapeHtml(label)}: ${count}">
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

            for (const filter of bar.querySelectorAll('.filter-btn')) {
                const active = currentSourceFilter.includes(filter.dataset.source);
                filter.classList.toggle('active', active);
                filter.setAttribute('aria-pressed', String(active));
            }
            _filterInstalledRows(document.getElementById('appList'), true);
            btn.focus({ preventScroll: true });
        })
    );
}

    function _normalizeInstalledName(value) {
        return value.normalize('NFD').replace(/\p{M}/gu, '').toLowerCase().trim();
    }

    // A busca e as lojas alteram a visibilidade. A seleção pertence à lista inteira.
    function _filterInstalledRows(list, resetScroll = false) {
        const games = list.id === 'appList';
        const input = document.getElementById(games ? 'gameNameSearch' : 'exeNameSearch');
        const query = _normalizeInstalledName(input.value);
        const sources = games && !currentSourceFilter.includes('all')
            ? new Set(currentSourceFilter.flatMap(key => FILTER_SOURCES[key] || [])) : null;
        let matches = 0;
        for (const row of list.querySelectorAll('.app-item')) {
            const hidden = (sources && !sources.has(row.dataset.source)) ||
                !row.dataset.searchName.includes(query);
            if (row.hidden !== hidden) row.hidden = hidden;
            if (!hidden) matches++;
        }
        let empty = list.querySelector('.app-search-empty');
        if (!matches && !empty) {
            empty = document.createElement('div');
            empty.className = 'app-search-empty';
            empty.setAttribute('role', 'status');
            empty.textContent = t('noInstalledMatch');
            list.appendChild(empty);
        } else if (matches) empty?.remove();
        if (resetScroll) list.scrollTop = 0;
    }

    for (const input of document.querySelectorAll('.add-name-search input')) {
        const list = document.getElementById(input.getAttribute('aria-controls'));
        const enterResults = () => {
            const first = list.querySelector('.app-item:not(.already-added):not([hidden])');
            if (first) focusModalNavigationTarget(first, input);
            else input.focus();
        };
        input.addEventListener('input', () => {
            if (list.querySelector('.app-item')) _filterInstalledRows(list, true);
        });
        input._doorpiVkbCallbacks = { onEnter: enterResults, onCancel: () => input.focus() };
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

        populateAppModal(allInstalledApps.filter(app => (app.AddedTo || app.addedTo) !== 'media'));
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
        const scanning = window.isBackgroundScanning;
        appList.innerHTML = `
            <div class="app-scan-empty" role="status">
                ${scanning ? '<div class="app-scan-pulse"></div>' : ''}
                <div>
                    <strong>${scanning ? t(appList.id === 'appListMedia' ? 'inlineScanSearchingApps' : 'inlineScanSearchingGames') : t('noAppsDetected')}</strong>
                    <span>${t('noAppsDetectedHint')}</span>
                </div>
            </div>`;
        const media = appList.id === 'appListMedia';
        _updateModalSelectionCounter(appList, media ? 'selectionCounterMedia' : 'selectionCounter',
            media ? 'selectionCounterMediaText' : 'selectionCounterText');
    }

    // Respostas da checagem leve não são uma troca de tela. Mantemos o DOM, o scroll
    // e o foco atuais; só os cards que realmente mudaram são atualizados.
    function _patchInstalledAppsModalInPlace() {
        const modal = document.getElementById('addGameContainer');
        const appList = document.getElementById('appList');
        if (!modal || modal.style.display === 'none' || !appList) return;

        if (!document.getElementById('view-apps')?.classList.contains('active')) {
            if (document.querySelector('#view-media-apps.active #subview-exe.active')) refreshInstalledAppsView();
            return;
        }
        const focusSnapshot = _captureInstalledAppsModalFocus();
        const nextFilterSignature = _filterBarSignature(allInstalledApps);
        const currentFilterSignature = Array.from(document.querySelectorAll('#filterBar .filter-btn'))
            .map(button => `${button.dataset.source}:${button.querySelector('.filter-count')?.textContent || '0'}`)
            .join('|');

        if (nextFilterSignature !== currentFilterSignature) {
            buildFilterBar(allInstalledApps);
        }

        const visibleApps = allInstalledApps.filter(app => (app.AddedTo || app.addedTo) !== 'media');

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

    const modal = document.getElementById('addGameContainer');
    const modalActions = document.getElementById('modalActions');
    const mediaActions = document.getElementById('mediaAppActions');
    const title = document.getElementById('modalTitle');
    const transitionId = ++_modalTransitionId;

    modalActions.style.display = 'none';
    if (mediaActions) mediaActions.style.display = 'none';
    document.getElementById('gameGrid').style.overflowX = 'hidden';
    modal.classList.remove('is-closing');
    for (const input of modal.querySelectorAll('.add-name-search input')) {
        input.value = '';
        input.placeholder = t('searchInstalledByName');
        input.setAttribute('aria-label', input.placeholder);
    }
    resetAddModalScrollPosition();
    modal.style.display = 'flex';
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

