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
        const artwork = item.staticVertical || item.vertical || '';
        overlay.innerHTML = `
            <section role="dialog" aria-modal="true" aria-labelledby="emulatorDiscSelectorTitle" class="disc-picker">
                ${artwork ? `<img src="${_escapeDiscSelectorText(artwork)}" alt="">` : ''}
                <div class="disc-picker-body">
                    ${item.name ? `<span>${t('emulatorDiscPicker')}</span>` : ''}
                    <h2 id="emulatorDiscSelectorTitle">${_escapeDiscSelectorText(item.name || t('emulatorDiscPicker'))}</h2>
                    <div class="disc-picker-list">
                        ${discPaths.map((path, index) => {
                            const fileName = _escapeDiscSelectorText(String(path).split(/[\\/]/).pop() || path);
                            return `<button type="button" class="emulator-disc-option" data-disc-index="${index}">
                                <strong>${t('emulatorDiscLabel', index + 1)}</strong>
                                <span title="${fileName}">${fileName}</span>
                            </button>`;
                        }).join('')}
                    </div>
                    <button type="button" id="emulatorDiscSelectorCancel" data-gamepad-hint="cancel">${t('btnBackLabel')}</button>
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
            if (event.key === 'Tab' || event.key.startsWith('Arrow')) {
                event.preventDefault();
                event.stopPropagation();
                const buttons = [...overlay.querySelectorAll('button')];
                const current = buttons.indexOf(document.activeElement);
                const delta = event.key === 'Tab' ? (event.shiftKey ? -1 : 1)
                    : event.key === 'ArrowUp' ? -1 : event.key === 'ArrowDown' ? 1 : 0;
                const next = event.key === 'Tab' ? (current + delta + buttons.length) % buttons.length
                    : Math.max(0, Math.min(buttons.length - 1, current + delta));
                buttons[next].focus();
                return;
            }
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

