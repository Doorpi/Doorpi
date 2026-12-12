function moveFocus(direction) {
    if (window.isGlobalLoading) return;
    if (window.DoorpiScreenshotGallery?.viewerOpen?.() && !document.querySelector('.context-menu.visible')) {
        window.DoorpiScreenshotGallery.moveViewer?.(direction);
        return;
    }

    if (window.DoorpiProfileSync?.isOpen?.()) {
        window.DoorpiProfileSync.moveFocus?.(direction);
        return;
    }

    if (isVkbOpenForNavigation()) {
        const items = Array.from(document.querySelectorAll('.vkb-key'));
        const current = document.activeElement;

        if (!current || !current.classList.contains('vkb-key')) {
            items[0]?.focus();
            return;
        }

        let target = findVkbCandidate(items, current, direction);
        if (target) target.focus();
        return;
    }

    const transientPicker = document.querySelector('.profile-photo-picker-overlay, .artwork-wizard-overlay');
    if (transientPicker) {
        const items = getNavigableItems();
        if (!items.length) return;
        const current = document.activeElement;
        if (handleProfilePhotoSearchDirection(direction, current)) return;
        if (handleArtworkWizardGridDirection(direction, current)) return;
        if (!items.includes(current)) { items[0]?.focus(); return; }
        const target = resolveExplicitNavTarget(current, direction) ||
            findSpatialCandidate(items, current, direction) ||
            findWrapCandidate(items, current, direction);
        if (target && target !== current) {
            target.focus({ preventScroll: true });
            revealArtworkWizardChoice(target);
            if (target.classList?.contains('profile-photo-choice')) revealProfilePhotoChoice(target);
            else if (target.id === 'profilePhotoSearchInput')
                target.closest('.profile-photo-picker-body')?.scrollTo({ top: 0, behavior: 'smooth' });
        }
        return;
    }

    if (isCtxMenuOpen) {
        if (direction === 'LEFT' || direction === 'RIGHT') { closeCtxMenu(); return; }
        const items = getCtxMenuItems();
        const idx = items.indexOf(document.activeElement);
        if (direction === 'DOWN') items[(idx + 1) % items.length]?.focus();
        if (direction === 'UP') items[(idx - 1 + items.length) % items.length]?.focus();
        return;
    }

    if (isEditModalOpen) {
        const items = getNavigableItems();
        if (!items.length) return;
        const current = document.activeElement;

        if (handleArtworkWizardGridDirection(direction, current)) return;

        if (!items.includes(current)) { items[0]?.focus(); return; }
        let target = resolveExplicitNavTarget(current, direction) ||
            findSpatialCandidate(items, current, direction) ||
            findWrapCandidate(items, current, direction);

        if (!target) {
            const idx = items.indexOf(current);
            if (direction === 'DOWN' && idx < items.length - 1) target = items[idx + 1];
            if (direction === 'UP' && idx > 0) target = items[idx - 1];
        }

        if (target && target !== current) {
            target.focus();
            revealArtworkWizardChoice(target);
        }
        return;
    }

    // 🟢 SETUP: ALGORITMO ORIGINAL RESTAURADO NA ÍNTEGRA
    if (isSetupOpen) {
        const items = getSetupItems();
        if (!items.length) return;
        const current = document.activeElement;

        if (!items.includes(current)) {
            items[0]?.focus();
            return;
        }

        let target = window._resolveSetupNavigationTarget?.(current, direction, items) ||
            findSpatialCandidate(items, current, direction);

        if (target && target !== current) {
            target.focus();

            // Scroll suave automático para não sumir da tela
            const container = document.getElementById('setupContainer');
            if (container) {
                const cr = container.getBoundingClientRect();
                const tr = target.getBoundingClientRect();
                if (tr.bottom > cr.bottom) container.scrollTop += (tr.bottom - cr.bottom) + 40;
                else if (tr.top < cr.top) container.scrollTop -= (cr.top - tr.top) + 40;
            }
        }
        return;
    }

    if (window.isSessionConflictPopupOpen?.()) {
        moveSessionConflictFocus(direction);
        return;
    }

    if (window.isDoorpiNotificationCenterOpen?.()) {
        moveNotificationCenterFocus(direction);
        return;
    }

    const items = getNavigableItems();
    if (!items.length) return;
    let current = document.activeElement;

    const executionOverlay = document.getElementById('gameLaunchOverlay');
    if (executionOverlay?.classList.contains('execution-lock-visible')) {
        if (!items.includes(current)) {
            items[0]?.focus();
            return;
        }

        if (direction === 'LEFT' || direction === 'RIGHT') {
            const idx = items.indexOf(current);
            const next = direction === 'RIGHT'
                ? items[(idx + 1) % items.length]
                : items[(idx - 1 + items.length) % items.length];
            next?.focus();
        }
        return;
    }

    if (!items.includes(current)) {
        if (current.classList.contains('filter-btn')) {
            const nf = Array.from(document.querySelectorAll('.filter-bar .filter-btn')).find(f => !f.classList.contains('active') && f.offsetWidth > 0);
            if (nf) { nf.focus(); return; }
        }
        // O card focado pode perder o foco DOM durante a transição de retorno
        // de um jogo. Reentra pelo último card do carrossel lembrado antes de
        // processar esta direção, em vez de começar no primeiro item (perfil).
        const rememberedHomeCard = window.DoorpiNavigation?.getEntryTarget?.('home');
        if (rememberedHomeCard && items.includes(rememberedHomeCard)) {
            rememberedHomeCard.focus({ preventScroll: true });
            if (document.activeElement === rememberedHomeCard)
                current = rememberedHomeCard;
        }
        if (!items.includes(current)) {
            items[0].focus();
            return;
        }
    }

    if (!isModalOpen) {
        const homeLayout = document.documentElement.getAttribute('data-doorpi-home-layout');
        const rearrangedHome = homeLayout === 'library-first' || homeLayout === 'custom';
        if (current?.id === 'btnTopProfile' && direction === 'DOWN') {
            window.DoorpiNavigation?.enter('home');
            return;
        }
        if (current?.id === 'btnTopProfile' && direction === 'LEFT' && window.DoorpiQuickPanel?.open) {
            window.DoorpiQuickPanel.open();
            return;
        }

        if (current?.classList?.contains('home-tab') && direction === 'LEFT' && window.DoorpiQuickPanel?.open) {
            const tabs = items.filter(el => el.classList.contains('home-tab'));
            if (tabs[0] === current) {
                window.DoorpiQuickPanel.open();
                return;
            }
        }

        let explicitHomeTarget = null;
        const homeGrid = current.closest('#mediaGrid, #gameGrid, #storesGrid');
        if (homeGrid) {
            const gridItems = items.filter(el => homeGrid.contains(el));
            if (direction === 'LEFT') {
                if (gridItems[0] === current && window.DoorpiQuickPanel?.open) {
                    window.DoorpiQuickPanel.open();
                    return;
                }
            }
            if (direction === 'RIGHT' && gridItems[gridItems.length - 1] === current) {
                explicitHomeTarget = gridItems[0] || null;
            }
            if (direction === 'UP') {
                const activeTab = document.querySelector('.home-tab.active');
                if (activeTab) { activeTab.focus(); return; }
            }
            if (!rearrangedHome && direction === 'DOWN') {
                if (typeof window.openNavMenu === 'function' && !window.isNavMenuOpen) { window.openNavMenu(0); return; }
            }
        }

        if (!rearrangedHome && current.classList.contains('home-tab') && direction === 'UP') {
            const profileBtn = document.getElementById('btnTopProfile');
            if (profileBtn) { profileBtn.focus(); return; }
        }

        let target = explicitHomeTarget || findSpatialCandidate(items, current, direction);
        // A relocated toolbar may be far from the avatar horizontally. Keep a
        // route to the profile even when the spatial cone finds no candidate.
        if (rearrangedHome && !target && direction === 'UP') {
            const profile = document.getElementById('btnTopProfile');
            if (profile && items.includes(profile) && profile !== current) target = profile;
        }
        if (rearrangedHome && !target && direction === 'DOWN' && typeof window.openNavMenu === 'function' && !window.isNavMenuOpen) {
            window.openNavMenu(0);
            return;
        }
        if (!target) {
            const tabs = items.filter(el => el.classList.contains('home-tab'));
            const cards = items.filter(el => !el.classList.contains('home-tab') && !el.classList.contains('top-profile-btn'));
            const group = current.classList.contains('home-tab') ? tabs : cards;

            if (direction === 'RIGHT' && group.length) target = group[0];
            else if (direction === 'LEFT' && group.length) target = group[group.length - 1];
        }
        if (!target) target = current;

        if (target && target !== current) {
            current._stopInteraction?.();
            if (typeof cancelHeroTransition === 'function') cancelHeroTransition();
            pendingInteractionCard = null;
            target.focus({ preventScroll: true });
            smoothHorizontalScroll(target, () => {
                if (document.activeElement === target || target.matches(':hover')) target._startInteraction?.();
            });
        }
        return;
    }

    const groups = getModalGroups();
    let groupName, groupItems;
    if (current.classList.contains('menu-tab')) { groupName = 'sidebar'; groupItems = groups.sidebar; }
    else if (current.classList.contains('filter-btn')) { groupName = 'filter'; groupItems = groups.filters; }
    else if (current.classList.contains('app-item')) { groupName = 'app'; groupItems = groups.apps; }
    else if (current.classList.contains('store-install-card')) { groupName = 'storeBtn'; groupItems = groups.storeBtns; }
    else if (current.closest?.('#emulatorActions')) { groupName = 'action'; groupItems = groups.actions; }
    else if (current.classList.contains('emulator-card-menu')) { groupName = 'emulatorMenu'; groupItems = groups.emulatorMenus; }
    else if (current.classList.contains('emulator-nav')) { groupName = 'emulator'; groupItems = groups.emulatorItems; }
    else if (current.classList.contains('icon-btn')) { groupName = 'folderBtn'; groupItems = groups.folderBtns; }
    else if (current.classList.contains('subtab')) { groupName = 'subtab'; groupItems = groups.subtabs; }
    else if (current.tagName === 'INPUT' || current.id === 'btnWebAppPaste' || current.id === 'btnWebAppBrowser') { groupName = 'input'; groupItems = groups.inputs; }
    else { groupName = 'action'; groupItems = groups.actions; }

    if (groupName === 'filter') _lastFocusedFilter = current;
    const sidebarRight = document.documentElement.getAttribute('data-doorpi-dialog-layout') === 'right';
    if (groupName === 'sidebar' && direction === (sidebarRight ? 'LEFT' : 'RIGHT') && !current.classList.contains('active')) {
        current.click();
        return;
    }

    if (groups.search && current === groups.search) {
        const controls = groups.filters.length ? groups.filters : groups.subtabs;
        const below = controls.includes(_lastFocusedFilter) ? _lastFocusedFilter
            : controls.find(el => el.classList.contains('active')) || controls[0];
        if (direction === 'DOWN') focusModalNavigationTarget(below || groups.apps[0] || groups.actions[0], current);
        if (direction === (sidebarRight ? 'RIGHT' : 'LEFT'))
            focusModalNavigationTarget(groups.sidebar.find(tab => tab.classList.contains('active')), current);
        return;
    }
    if (groups.search && direction === 'UP' && (groupName === 'filter' || groupName === 'subtab')) {
        const above = findSpatialCandidate(groupItems, current, direction);
        focusModalNavigationTarget(above || groups.search, current);
        return;
    }

    // Nas duas listas, só a última linha habilitada dá acesso ao rodapé.
    // A ordem dos itens independe da rolagem e da posição da barra lateral.
    if (groupName === 'app') {
        _lastFocusedApp = current;
        const index = groups.apps.indexOf(current);
        let next;
        if (direction === 'UP' || direction === 'DOWN') {
            next = groups.apps[index + (direction === 'UP' ? -1 : 1)]
                || getGroupTransition(direction, groupName, groups, current);
        } else if (direction === (sidebarRight ? 'RIGHT' : 'LEFT')) {
            next = groups.sidebar.find(tab => tab.classList.contains('active'));
        }
        focusModalNavigationTarget(next, current);
        return;
    }
    if (groups.apps.includes(_lastFocusedApp) && (
        (groupName === 'sidebar' && direction === (sidebarRight ? 'LEFT' : 'RIGHT')) ||
        (groupName === 'action' && direction === 'UP')
    )) {
        focusModalNavigationTarget(_lastFocusedApp, current);
        return;
    }

    if (sidebarRight && current.closest('#addGameContainer')) {
        const target = resolveExplicitNavTarget(current, direction) || findSpatialCandidate(items, current, direction);
        focusModalNavigationTarget(target, current);
        return;
    }

    let target = null;
    if (groups.activeTab === 'view-emulators' &&
        groupName === 'emulator' &&
        current.classList.contains('emulator-card-launch') &&
        direction === 'UP') {
        target = current.closest('.emulator-library-card')?.querySelector('.emulator-card-menu') || null;
    } else if (groups.activeTab === 'view-emulators' &&
        groupName === 'emulatorMenu' &&
        direction === 'DOWN') {
        target = current.closest('.emulator-library-card')?.querySelector('.emulator-card-launch') || null;
    } else if (!(groupName === 'sidebar' && direction === 'RIGHT')) {
        target = findSpatialCandidate(groupItems.filter(i => items.includes(i)), current, direction);
    }

    if (!target) target = getGroupTransition(direction, groupName, groups, current);

    if (!target) {
        if (groupName === 'emulator') target = findWrapCandidate(groupItems.filter(i => items.includes(i)), current, direction);
    }

    if (!target) target = current;

    focusModalNavigationTarget(target, current);
}

function focusModalNavigationTarget(target, current) {
    if (!target || target === current) return;
    target.focus({ preventScroll: true });
    target.scrollIntoView({ behavior: 'instant', block: 'nearest', inline: 'nearest' });
    if (window._gpNavigating) window.DoorpiUiSound?.play('move');
    signalNavigation();
}

window.focusFeaturedCard = function () {
    return window.DoorpiNavigation.enter('home');
};

function focusItemByIndex(index) {
    const items = getNavigableItems();
    if (!items.length) return;
    const el = items[(index + items.length) % items.length];
    el.focus({ preventScroll: !isModalOpen });
    if (isModalOpen) el.scrollIntoView({ behavior: 'smooth', block: 'nearest', inline: 'nearest' });
    else smoothHorizontalScroll(el);
}

