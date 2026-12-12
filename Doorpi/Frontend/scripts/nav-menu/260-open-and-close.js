    // ── Abrir / Fechar ────────────────────────────────────────────────────────
    async function open(startIdx = 0) {
        if (window.isDoorpiUpdatePromptOpen?.() || document.querySelector('.doorpi-update-prompt.is-visible')) return;
        if (window.isDoorpiOverlayOpen?.() || window.isModalOpen || window.isSetupOpen || window._vkbIsOpen) return;
        if (window.isNavMenuOpen || _navMenuPhase !== 'closed' || window.isDoorpiSessionTransitionActive?.()) return;
        const requestedIdx = Number(startIdx);
        if (arguments.length > 0 && Number.isFinite(requestedIdx)) {
            _catIdx = Math.max(0, Math.min(CATS.length - 1, requestedIdx));
        }
        const lifecycleToken = ++_navMenuLifecycleToken;
        window.isNavMenuOpen = true;
        _navMenuPhase = 'opening';
        window._navMenuPhase = _navMenuPhase;

        document.body.classList.remove('nav-menu-closing');

        const topProf = document.getElementById('btnTopProfile');

        _lastFocus = document.activeElement;
        window.pauseDoorpiArtworkForTransition?.(_lastFocus);

        _buildOverlay();
        _overlay.classList.remove('nav-menu-input-released');
        _overlay.style.display = 'flex';
        window.updateNavHint?.();
        const loading = _loadJSONs();
        if (!_dualPaneContainer || _dirtyLibraryPanes.size) await loading;
        if (lifecycleToken !== _navMenuLifecycleToken || !window.isNavMenuOpen || _navMenuPhase !== 'opening') return;

        const body = document.getElementById('navContentBody');
        const initialPane = CATS[_catIdx]?.id;
        if (body && (initialPane === 'games' || initialPane === 'media')) {
            _attachDualPane(body);
            _applyPaneVisibility(initialPane);
            const initialGrid = initialPane === 'media' ? _lazyGridMedia : _lazyGrid;
            initialGrid?.warmInitialPage?.();
        }
        if (lifecycleToken !== _navMenuLifecycleToken || !window.isNavMenuOpen || _navMenuPhase !== 'opening') return;

        // Compose/layout in a separate frame; don't start transform animation
        // in the same task that inserts cards and synchronously measures them.
        _topbarFocus = true;
        _selectCat(_catIdx);
        void _overlay.offsetWidth;
        await new Promise((resolve, reject) => requestAnimationFrame(() => {
            if (lifecycleToken !== _navMenuLifecycleToken || !window.isNavMenuOpen || _navMenuPhase !== 'opening') { resolve(); return; }
            try {
                // Compose before revealing: the Home remains on screen during cold reads.
                document.body.classList.add('nav-menu-active');
                if (topProf) topProf.classList.add('nav-menu-hidden');
                _runNavMenuTransition(() => {
                    if (lifecycleToken === _navMenuLifecycleToken && window.isNavMenuOpen && _navMenuPhase === 'opening') {
                        _navMenuPhase = 'open';
                        window._navMenuPhase = _navMenuPhase;
                        (_catIdx === 1 ? _lazyGridMedia : _lazyGrid)?.resumeBuild?.();
                    }
                });
                _overlay.classList.add('visible');
                resolve();
            } catch (error) { reject(error); }
        }));
    }

    function close(afterClose) {
        if (!window.isNavMenuOpen || _navMenuPhase === 'closing') return;
        _clearProfileOverviewCarousel();
        _stopPersonalizationPreview();
        _stopLibraryDirectionHold({ settle: false });
        if (_settingsSubView === 'bluetooth' && _bluetoothUpdateStatus?.discovering)
            postToHost?.({ action: 'stopBluetoothDiscovery' });
        if (_settingsSubView === 'sound') window.DoorpiSoundUI?.closeDrawer?.('settings');
        if (document.querySelector('.context-menu.visible')) window._ctxMenuClose?.();
        const lifecycleToken = ++_navMenuLifecycleToken;
        _navMenuPhase = 'closing';
        window._navMenuPhase = _navMenuPhase;

        document.body.classList.remove('nav-menu-active');
        document.body.classList.add('nav-menu-closing');
        
        const topProf = document.getElementById('btnTopProfile');
        if (topProf) topProf.classList.remove('nav-menu-hidden');

        _overlay?.classList.add('nav-menu-input-released');

        _runNavMenuTransition(() => {
            if (lifecycleToken !== _navMenuLifecycleToken || _navMenuPhase !== 'closing') return;
            if (_overlay) _overlay.style.display = 'none';
            document.body.classList.remove('nav-menu-closing');
            _overlay?.classList.remove('nav-menu-input-released');
            _releaseNavMenuInput(lifecycleToken);
            _navMenuPhase = 'closed';
            window._navMenuPhase = _navMenuPhase;
            window.resumeDoorpiArtworkAfterTransition?.(_lastFocus);
            if (typeof afterClose === 'function') afterClose();
        });
        _overlay?.classList.remove('visible');
    }

