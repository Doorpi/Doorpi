    // ── Novo Hub de Configurações ─────────────────────────────────────────────
    const svgControls = `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.5" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true" focusable="false">
        <path d="M8 6.5h8c2.6 0 4.1 1.6 4.7 4.3l1 4.5c.6 2.8-1.8 4.2-3.7 2.4L15.5 15h-7L6 17.7c-1.9 1.8-4.3.4-3.7-2.4l1-4.5C3.9 8.1 5.4 6.5 8 6.5Z"/>
        <path d="M6.5 10.8h3m-1.5-1.5v3"/><g fill="currentColor" stroke="none"><circle cx="15.5" cy="11.7" r=".9"/><circle cx="18" cy="9.9" r=".9"/></g>
    </svg>`;
    window.addEventListener('doorpi:screenshot-gallery-rendered', event => {
        if (event.detail?.surface !== 'settings' || _settingsSubView !== 'screenshots') return;
        const body = document.getElementById('navContentBody');
        const viewer = document.querySelector('.shot-viewer');
        if (viewer) {
            _contentItems = [viewer];
        } else {
            const cards = Array.from(body?.querySelectorAll('.shot-game-card, .shot-photo-card, .shot-empty') || []);
            const controls = Array.from(body?.querySelectorAll('[data-shot-back-games], [data-shot-back-settings], [data-shot-folder]') || []);
            _contentItems = [...cards, ...controls];
        }
        const focusTarget = event.detail?.focusSelector ? (viewer || body?.querySelector(event.detail.focusSelector)) : null;
        const focusIdx = focusTarget ? _contentItems.indexOf(focusTarget) : -1;
        _contentIdx = focusIdx >= 0 ? focusIdx : Math.max(0, Math.min(_contentIdx, _contentItems.length - 1));
        _updateContentFocus();
    });
    function _renderSettingsLegacy(body) {
        if (_settingsSubView === 'screenshots') { window.DoorpiScreenshotGallery?.renderInto?.(body, 'settings'); return; }
        if (_settingsSubView === 'accountHub') { _renderSettingsAccountHub(body); return; }
        if (_settingsSubView === 'account') { _renderSettingsAccount(body); return; }
        if (_settingsSubView === 'extensions') { _renderSettingsExtensions(body); return; }
        if (_settingsSubView === 'sharing') { _renderSettingsSharing(body); return; }
        if (_settingsSubView === 'system') { _renderSettingsSystemV2(body); return; }
        if (_settingsSubView === 'devicesHub' || _settingsSubView === 'connectivityHub') { _renderSettingsDevicesHub(body); return; }
        if (_settingsSubView === 'bluetooth') { _renderSettingsBluetooth(body); return; }
        if (_settingsSubView === 'wifi') { _renderSettingsWifi(body); return; }
        if (_settingsSubView === 'sound') { _renderSettingsSound(body); return; }
        const svgUser = `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.5"><path d="M20 21v-2a4 4 0 0 0-4-4H8a4 4 0 0 0-4 4v2"/><circle cx="12" cy="7" r="4"/></svg>`;
        const svgSys = `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.5"><rect x="2" y="3" width="20" height="14" rx="2" ry="2"/><line x1="8" y1="21" x2="16" y2="21"/><line x1="12" y1="17" x2="12" y2="21"/></svg>`;
        const svgExt = `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.5"><path d="M21 16V8a2 2 0 0 0-1-1.73l-7-4a2 2 0 0 0-2 0l-7 4A2 2 0 0 0 3 8v8a2 2 0 0 0 1 1.73l7 4a2 2 0 0 0 2 0l7-4A2 2 0 0 0 21 16z"/><polyline points="3.27 6.96 12 12.01 20.73 6.96"/><line x1="12" y1="22.08" x2="12" y2="12"/></svg>`;

        body.innerHTML = `
        <div class="nav-settings-grid">
            <button class="nav-settings-card" id="setAccount" tabindex="-1">
                <div class="settings-card-icon">${svgUser}</div>
                <div class="settings-card-info">
                    <h3>${_t('navSetAccount', 'Conta e Perfil')}</h3>
                    <p>${_t('navSetAccountDesc', 'Editar avatar, nome, API Key e usuários')}</p>
                </div>
            </button>
            <button class="nav-settings-card" id="setSystem" tabindex="-1">
                <div class="settings-card-icon">${svgSys}</div>
                <div class="settings-card-info">
                    <h3>${_t('navSetSystem', 'Sistema')}</h3>
                    <p>${_t('navSetSystemDesc', 'Ajustes de inicialização do console e acesso à área de trabalho')}</p>
                </div>
            </button>
            <button class="nav-settings-card" id="setControls" tabindex="-1">
                <div class="settings-card-icon">${svgControls}</div>
                <div class="settings-card-info">
                    <h3>${_t('controlsSettingsTitle', 'Controles')}</h3>
                    <p>${_t('controlsSettingsDesc', 'Perfis reutilizáveis para apps, web apps e lojas')}</p>
                </div>
            </button>
            <button class="nav-settings-card" id="setExt" tabindex="-1">
                <div class="settings-card-icon">${svgExt}</div>
                <div class="settings-card-info">
                    <h3>${_t('navSetExt', 'Extensões')}</h3>
                    <p>${_t('navSetExtDesc', 'Gerenciar plugins e integrações')}</p>
                </div>
            </button>
        </div>
    `;

        _contentItems = [
            body.querySelector('#setAccount'),
            body.querySelector('#setSystem'),
            body.querySelector('#setControls'),
            body.querySelector('#setExt')
        ].filter(Boolean);

        body.querySelector('#setAccount')?.addEventListener('click', () => {
            _settingsSubView = 'accountHub'; _contentIdx = 0; _renderContent('settings'); _updateContentFocus();
        });

        body.querySelector('#setSystem')?.addEventListener('click', () => {
            _settingsSubView = 'system'; _systemSubView = null; _contentIdx = 0; _renderContent('settings'); _updateContentFocus();
        });

        body.querySelector('#setControls')?.addEventListener('click', () => {
            window.DoorpiControls?.open?.();
        });

        body.querySelector('#setExt')?.addEventListener('click', () => {
            window.openExtensionsManager?.();
        });

        _contentItems.forEach((btn, idx) => {
            btn.addEventListener('mouseenter', () => {
                _topbarFocus = false; _contentIdx = idx; _updateContentFocus();
            });
        });
    }

    let _settingsHomeReturn = null;
    function _renderSettings(body) {
        body.classList.toggle('settings-home-active', !_settingsSubView);
        if (_settingsSubView === 'personalization') { _renderPersonalization(body); return; }
        if (_settingsSubView === 'themes') { _renderThemes(body); return; }
        if (_settingsSubView === 'webPermissions') { _renderWebPermissions(body); return; }
        if (_settingsSubView) {
            _renderSettingsLegacy(body);
            return;
        }

        const svgUser = `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.5"><path d="M20 21v-2a4 4 0 0 0-4-4H8a4 4 0 0 0-4 4v2"/><circle cx="12" cy="7" r="4"/></svg>`;
        const svgDevices = `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.45" stroke-linecap="round" stroke-linejoin="round"><rect x="3" y="5.2" width="9.4" height="13.6" rx="2.1"/><circle cx="7.7" cy="14.1" r="2.15"/><circle cx="7.7" cy="9.1" r=".72" fill="currentColor" stroke="none"/><path d="M16.5 6.2v11.6l3.6-3.6-3.6-2.2 3.6-2.2-3.6-3.6Z"/></svg>`;
        const svgPower = `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.5"><path d="M12 2v10"/><path d="M18.4 6.6a9 9 0 1 1-12.8 0"/></svg>`;
        const svgStorage = `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.5" stroke-linecap="round" stroke-linejoin="round"><ellipse cx="12" cy="5.5" rx="8" ry="3.5"/><path d="M4 5.5v6c0 1.93 3.58 3.5 8 3.5s8-1.57 8-3.5v-6"/><path d="M4 11.5v6c0 1.93 3.58 3.5 8 3.5s8-1.57 8-3.5v-6"/></svg>`;
        const svgVideo = `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.5" stroke-linecap="round" stroke-linejoin="round"><rect x="3" y="5" width="18" height="12" rx="2"/><path d="M8 21h8"/><path d="M12 17v4"/></svg>`;
        const svgUpdate = `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.5" stroke-linecap="round" stroke-linejoin="round"><path d="M20 12a8 8 0 1 1-2.34-5.66"/><path d="M20 4v6h-6"/></svg>`;
        const svgExt = `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.5"><path d="M21 16V8a2 2 0 0 0-1-1.73l-7-4a2 2 0 0 0-2 0l-7 4A2 2 0 0 0 3 8v8a2 2 0 0 0 1 1.73l7 4a2 2 0 0 0 2 0l7-4A2 2 0 0 0 21 16z"/><polyline points="3.27 6.96 12 12.01 20.73 6.96"/><line x1="12" y1="22.08" x2="12" y2="12"/></svg>`;

        const icon = paths => `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.5" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">${paths}</svg>`;
        const svgTheme = icon('<path d="M12 3a9 9 0 0 0 0 18c1.7 0 2.3-1.4 1.5-2.7C12 16 13 14 15.5 14H18c2 0 3-1.6 3-3.5C21 6.4 17 3 12 3Z"/><circle cx="7" cy="12" r=".8"/><circle cx="10" cy="8" r=".8"/><circle cx="15" cy="8" r=".8"/>');
        const svgCapture = icon('<rect x="3" y="4" width="18" height="16" rx="2"/><path d="m3 17 5-5 4 4 3-3 6 6"/><circle cx="15.5" cy="9" r="1.5"/>');
        const svgPermissions = icon('<path d="m12 2 8 3v6c0 5-4 9-8 11-4-2-8-6-8-11V5l8-3Z"/><path d="m8.5 12 2.5 2.5 4.5-5"/>');
        const entries = [
            {
                id: 'setThemes', group: 'Experiência', icon: svgTheme,
                title: 'Personalização do sistema', short: 'Temas, introdução e som de conquistas',
                description: 'Escolha o que aparece ao ligar o Doorpi e personalize o visual da interface.',
                scope: ['Introdução', 'Vídeo personalizado', 'Temas', 'Som de conquistas'], action: 'personalization'
            },
            {
                id: 'setAccount', group: 'Conta', icon: svgUser,
                title: _t('navSetAccount', 'Conta e perfis'),
                short: 'Usuários, dados pessoais e contas dos apps',
                description: 'Gerencie quem usa o Doorpi, os dados de cada perfil e como as contas dos aplicativos são compartilhadas.',
                scope: ['Perfil e avatar', 'Sincronização', 'Usuários locais', 'Contas dos apps'],
                action: 'account'
            },
            {
                id: 'setControls', group: 'Experiência', icon: svgControls,
                title: _t('controlsSettingsTitle', 'Controles'),
                short: 'Comandos globais e perfis por aplicativo',
                description: 'Personalize comandos, atalhos e comportamento do ponteiro para cada jogo, aplicativo ou serviço web.',
                scope: ['Perfis de controle', 'Atalhos globais', 'Mouse e teclado', 'Comandos primários'],
                action: 'controls'
            },
            {
                id: 'setScreenshots', group: 'Experiência', icon: svgCapture,
                title: _t('screenshotGalleryTitle', 'Galeria de capturas'),
                short: _t('screenshotGalleryShort', 'Capturas de gameplay agrupadas por jogo'),
                description: _t('screenshotGalleryDescription', 'Revise, organize e remova capturas feitas durante suas partidas.'),
                scope: ['Por jogo', 'Data e horário', 'Mover capturas', 'Local de salvamento'],
                action: 'screenshots'
            },
            {
                id: 'setDevices', group: 'Experiência', icon: svgDevices,
                title: 'Dispositivos e som',
                short: 'Bluetooth, áudio e acessórios conectados',
                description: 'Conecte acessórios e escolha como o Doorpi e o Windows reproduzem áudio na sua configuração.',
                scope: ['Bluetooth', 'Saída de áudio', 'Volume do sistema', 'Sons do Doorpi'],
                action: 'devices'
            },
            {
                id: 'setVideo', group: 'Experiência', icon: svgVideo,
                title: 'Tela e interface',
                short: 'Escala visual para TV ou monitor',
                description: 'Ajuste a escala da interface para preservar legibilidade e espaço útil em diferentes telas e distâncias.',
                scope: ['Escala da interface', 'Área segura', 'Legibilidade', 'Pré-visualização'],
                action: 'video'
            },
            {
                id: 'setStartup', group: 'Sistema', icon: svgPower,
                title: 'Inicialização',
                short: 'Boot, modo console e área de trabalho',
                description: 'Defina como o Doorpi inicia com o Windows e quais caminhos ficam disponíveis ao entrar no sistema.',
                scope: ['Início automático', 'Modo console', 'Game Bar', 'Área de trabalho'],
                action: 'startup'
            },
            {
                id: 'setStorage', group: 'Sistema', icon: svgStorage,
                title: 'Armazenamento',
                short: 'Discos, espaço ocupado e programas',
                description: 'Entenda como o espaço está sendo usado e abra o desinstalador oficial dos programas instalados no Windows.',
                scope: ['Uso por categoria', 'Discos disponíveis', 'Programas instalados', 'Desinstalação assistida'],
                action: 'storage'
            },
            {
                id: 'setUpdates', group: 'Sistema', icon: svgUpdate,
                title: 'Atualizações',
                short: 'Doorpi, Windows e drivers gráficos',
                description: 'Consulte versões e mantenha o Doorpi, o Windows e os componentes gráficos atualizados em um só lugar.',
                scope: ['Doorpi e Updater', 'Windows Update', 'Drivers de vídeo', 'Notas da versão'],
                action: 'updates'
            },
            {
                id: 'setWebPermissions', group: 'Sistema', icon: svgPermissions,
                title: _t('webPermissionsTitle', 'Permissões dos apps'),
                short: _t('webPermissionsShort', 'Câmera e microfone por aplicativo e site'),
                description: _t('webPermissionsDescription', 'Câmera e microfone autorizados ou bloqueados neste perfil. Streamings integrados, localização e notificações continuam bloqueados.'),
                scope: [_t('webPermissionCamera', 'Câmera'), _t('webPermissionMicrophone', 'Microfone')],
                action: 'webPermissions'
            },
            {
                id: 'setExt', group: 'Sistema', icon: svgExt,
                title: _t('navSetExt', 'Extensões'),
                short: 'Recursos adicionais e integrações',
                description: 'Adicione integrações ao navegador e gerencie recursos opcionais instalados no Doorpi.',
                scope: ['Extensões instaladas', 'Loja de extensões', 'Instalação por link', 'Gerenciamento'],
                action: 'extensions'
            }
        ];

        const groupMarkup = ['Conta', 'Experiência', 'Sistema'].map(group => `
            <section class="nav-settings-home-group" aria-label="${group}">
                <span class="nav-settings-home-group-title">${group}</span>
                <div class="nav-settings-home-list">
                    ${entries.filter(entry => entry.group === group).map(entry => `
                        <button class="nav-settings-home-item" id="${entry.id}" data-settings-action="${entry.action}" tabindex="-1">
                            <span class="nav-settings-home-icon">${entry.icon}</span>
                            <span class="nav-settings-home-copy">
                                <strong>${entry.title}</strong>
                                <small>${entry.short}</small>
                            </span>
                            <span class="nav-settings-home-chevron" aria-hidden="true">›</span>
                        </button>`).join('')}
                </div>
            </section>`).join('');

        body.innerHTML = `
            <div class="nav-settings-home">
                <nav class="nav-settings-home-nav" aria-label="Categorias de configurações">${groupMarkup}</nav>
                <aside class="nav-settings-home-preview" id="navSettingsHomePreview" aria-live="polite"></aside>
            </div>`;

        const preview = body.querySelector('#navSettingsHomePreview');
        const list = body.querySelector('.nav-settings-home-nav');
        const renderPreview = entry => {
            if (!preview || !entry || preview.dataset.entry === entry.id) return;
            preview.dataset.entry = entry.id;
            preview.innerHTML = `
                <div class="nav-settings-home-preview-main">
                    <div class="nav-settings-home-preview-icon" aria-hidden="true">${entry.icon}</div>
                    <h3>${entry.title}</h3>
                    <p>${entry.description}</p>
                    <div class="nav-settings-home-scope">
                        ${entry.scope.map(item => `<span>${item}</span>`).join('')}
                    </div>
                </div>
                ${_settingsActionHints()}`;
        };

        // Groups determine the displayed order; navigation must use that same order.
        const entriesById = new Map(entries.map(entry => [entry.id, entry]));
        _contentItems = Array.from(body.querySelectorAll('.nav-settings-home-item'));
        if (_settingsHomeReturn && _sameId(_settingsHomeReturn.user, _menuDataUserId)) {
            const index = _contentItems.findIndex(item => item.id === _settingsHomeReturn.id);
            if (index >= 0) {
                _contentIdx = index;
                list.scrollTop = _settingsHomeReturn.scroll;
            }
        }
        _settingsHomeReturn = null;
        renderPreview(entriesById.get(_contentItems[Math.max(0, Math.min(_contentItems.length - 1, _contentIdx))]?.id));

        const openSystemDetail = detail => {
            _settingsReturnToRoot = true;
            _settingsSubView = 'system';
            _systemSubView = detail;
            if (detail === 'updates') _systemUpdatesSubView = 'hub';
            if (detail === 'storage') _storageView = 'overview';
            _contentIdx = detail === 'video' ? 2 : 1;
            _renderContent('settings');
            _updateContentFocus();
        };

        _contentItems.forEach((button, index) => {
            const entry = entriesById.get(button.id);
            button.addEventListener('focus', () => renderPreview(entry));
            button.addEventListener('mousemove', () => {
                if (!_topbarFocus && _contentIdx === index) return;
                _topbarFocus = false;
                _contentIdx = index;
                _updateContentFocus();
            });
            button.addEventListener('click', () => {
                if (_topbarFocus || _contentIdx !== index) {
                    _contentIdx = index;
                    _setTopbarFocus(false);
                }
                if (entry.action !== 'controls') {
                    _settingsHomeReturn = { id: entry.id, user: _menuDataUserId, scroll: list.scrollTop };
                }
                switch (entry.action) {
                    case 'personalization':
                        _startPersonalization(false);
                        _renderContent('settings'); _setTopbarFocus(false);
                        break;
                    case 'account':
                        _settingsReturnToRoot = false;
                        _settingsSubView = 'accountHub';
                        _contentIdx = 0;
                        _renderContent('settings');
                        _updateContentFocus();
                        break;
                    case 'controls':
                        window.DoorpiControls?.open?.();
                        break;
                    case 'screenshots':
                        window.DoorpiScreenshotGallery?.enter();
                        _settingsReturnToRoot = true;
                        _settingsSubView = 'screenshots';
                        _contentIdx = 0;
                        _renderContent('settings');
                        _updateContentFocus();
                        break;
                    case 'webPermissions':
                        _settingsSubView = 'webPermissions';
                        _contentIdx = 0;
                        _renderContent('settings');
                        _updateContentFocus();
                        break;
                    case 'devices':
                        _settingsReturnToRoot = true;
                        _settingsSubView = 'devicesHub';
                        _systemSubView = null;
                        _contentIdx = 0;
                        _renderContent('settings');
                        _updateContentFocus();
                        break;
                    case 'video': openSystemDetail('video'); break;
                    case 'startup': openSystemDetail('startup'); break;
                    case 'storage': openSystemDetail('storage'); break;
                    case 'updates': openSystemDetail('updates'); break;
                    case 'extensions': window.openExtensionsManager?.(); break;
                }
            });
        });
    }

    function _updateAutoStartUI() {
        const toggle = document.getElementById('autoStartToggle');
        const desc = document.getElementById('autoStartDesc');
        if (toggle) toggle.classList.toggle('on', _autoStartEnabled);
        if (desc) desc.textContent = _autoStartEnabled
            ? _t('autoStartOn', 'Ativo — o app inicia automaticamente com o Windows')
            : _t('autoStartOff', 'Desativado — não inicia automaticamente');
    }

    function _updateSystemUpdateUI() {
        const status = _systemUpdateStatus || {};
        const badge = document.getElementById('systemUpdateBadge');
        const title = document.getElementById('systemUpdateTitle');
        const sub = document.getElementById('systemUpdateSub');
        const versions = document.getElementById('systemUpdateVersions');
        const changelog = document.getElementById('systemUpdateChangelog');
        const startBtn = document.getElementById('navCardStartUpdate');

        const hasUpdate = !!(status.doorpiUpdateAvailable || status.updaterUpdateAvailable);
        const busy = ['checking','downloading','installing'].includes(status.status);
        const tabState = document.getElementById('updatesTabDoorpiState');

        const phase = { checking:'quickChecking', downloading:'windowsUpdateDownloading', installing:'windowsUpdateInstalling',
            error:'quickError', 'not-configured':'updateSetupNeeded' }[status.status];
        const stateLabel = phase ? _t(phase) : status.forceUpdate ? _t('updateRequired') : hasUpdate ? _t('quickAvailable') :
            _t(status.lastCheckedAt ? 'quickUpdated' : 'updateUnchecked');
        if (tabState) tabState.textContent = stateLabel;
        if (badge) {
            badge.textContent = stateLabel;
            badge.dataset.state = status.status || 'idle';
        }

        if (title) {
            title.textContent = hasUpdate
                ? _t('sysUpdateAvailableTitle', 'Atualização disponível')
                : _t('sysUpdateTitle', 'Atualizações do sistema');
        }

        if (sub) {
            sub.textContent = status.message || _t('sysUpdateIdle', 'Atualizações ainda não verificadas.');
        }

        if (versions) {
            const remoteDoorpi = status.doorpiUpdateAvailable && status.remoteDoorpiVersion ? ` → ${_esc(status.remoteDoorpiVersion)}` : '';
            const remoteUpdater = status.updaterUpdateAvailable && status.remoteUpdaterVersion ? ` → ${_esc(status.remoteUpdaterVersion)}` : '';
            versions.innerHTML = `
                <span>Doorpi ${_esc(status.localDoorpiVersion || '—')}${remoteDoorpi}</span>
                ${status.updaterUpdateAvailable ? `<span>Updater ${_esc(status.localUpdaterVersion || '—')}${remoteUpdater}</span>` : ''}
            `;
        }

        if (changelog) {
            const entries = Array.isArray(status.changelog) ? status.changelog : [];
            const renderedEntries = entries
                .filter(entry => entry && (entry.title || entry.version || (entry.items || []).length))
                .map(entry => {
                    const items = Array.isArray(entry.items) ? entry.items : [];
                    const version = entry.version ? `<span class="nav-release-entry-version">${_esc(entry.version)}</span>` : '';
                    return `
                        <article class="nav-release-entry">
                            <div class="nav-release-entry-title">${_esc(entry.title || 'Doorpi')}${version}</div>
                            ${items.length ? `<ul>${items.map(item => `<li>${_esc(item)}</li>`).join('')}</ul>` : ''}
                        </article>`;
                })
                .join('');

            changelog.innerHTML = `
                <div class="nav-release-notes-head">${_t('sysUpdateReleaseNotes', 'Notas da versão')}</div>
                ${renderedEntries || `<div class="nav-release-entry">${_t('sysUpdateNoChangelog', '')}</div>`}`;
        }

        if (startBtn) {
            startBtn.disabled = busy;
            startBtn.classList.toggle('visible', hasUpdate);
            startBtn.style.display = hasUpdate ? '' : 'none';
        }

        if (window._updateBootModeUI && document.getElementById('systemUpdatePanel')) {
            window._updateBootModeUI();
        }
    }

