window.AppStore = (() => {
    const _state = {
        games: [],
        media: [],
        stores: [],
        featuredId: { games: null, media: null, stores: null },
        newIds: new Set(),
        pendingArtwork: { games: new Map(), media: new Map() }
    };

    const _subscribers = new Map();
    const _artworkRequests = new Map();

    function _notify(channel, payload) {
        (_subscribers.get(channel) || []).forEach(fn => {
            try { fn(payload); } catch (e) { console.error('[Store] subscriber error:', e); }
        });
    }

    function _normalize(raw, channel) {
        let id = raw.id || raw.Id || raw.appId || raw.launchUrl || raw.LaunchUrl || raw.path || raw.Path || raw.Url || raw.url || '';

        const possibleIds = [raw.id, raw.Id, raw.appId, raw.launchUrl, raw.LaunchUrl, raw.path, raw.Path, raw.Url, raw.url, id].filter(Boolean);
        const isSessionNew = possibleIds.some(pid => window.newGameIdsThisSession?.has(pid) || window.newGameIdsThisSession?.has(pid.replace(/\/$/, '')));

        if ((raw.isNew || raw.IsNew) || isSessionNew) _state.newIds.add(id);
        else _state.newIds.delete(id);

        if (channel === 'games') {
            return {
                id, name: raw.name || raw.Name || '', path: raw.path || raw.Path || '',
                launchUrl: raw.launchUrl || raw.LaunchUrl || '', channel: 'games', appType: 'game',
                launchCommand: raw.launchCommand || raw.LaunchCommand || '',
                emulatorDiscPaths: raw.emulatorDiscPaths || raw.EmulatorDiscPaths || [],
                staticVertical: raw.staticImageData || raw.GridStaticImage || raw.staticVertical || '',
                staticHorizontal: raw.staticHorizontalImage || raw.GridHorizontalStaticImage || raw.staticHorizontal || '',
                staticHero: raw.staticHero || raw.HeroStaticImage || '', staticLogo: raw.staticLogo || raw.LogoStaticImage || '',
                vertical: raw.imageData || raw.GridImage || raw.vertical || '',
                horizontal: raw.horizontalImage || raw.GridHorizontalImage || raw.horizontal || '',
                heroSourceUrl: raw.heroSourceUrl || raw.HeroSourceUrl || '',
                hero: raw.hero || raw.HeroImage || '', logo: raw.logo || raw.LogoImage || '',
                trailerSource: raw.trailerSource || raw.TrailerSource || '',
                trailerType: raw.trailerType || raw.TrailerType || '',
                iconBase64: raw.iconBase64 || raw.IconBase64 || '',
                totalPlaytimeMinutes: Number(raw.totalPlaytimeMinutes ?? raw.TotalPlaytimeMinutes ?? 0) || 0,
                lastSessionMinutes: Number(raw.lastSessionMinutes ?? raw.LastSessionMinutes ?? 0) || 0,
                lastPlayed: raw.lastPlayed || raw.LastPlayed || '',
                hasBeenPlayed: !!(raw.hasBeenPlayed ?? raw.HasBeenPlayed ??
                    ((raw.totalPlaytimeMinutes ?? raw.TotalPlaytimeMinutes ?? 0) > 0)),
                isAnimated: raw.isAnimated || false,
                source: raw.source || raw.Source || '',
                emulatorId: raw.emulatorId || raw.EmulatorId || '',
                emulatorName: raw.emulatorName || raw.EmulatorName || '',
                emulatorDetectedName: raw.emulatorDetectedName || raw.EmulatorDetectedName || '',
                isAdminLocked: raw.isAdminLocked || raw.IsAdminLocked || false,
                adminLockReason: raw.adminLockReason || raw.AdminLockReason || '',
            };
        }

        if (channel === 'stores') {
            return {
                id, name: raw.Name || raw.name || '', url: raw.Id || raw.id || id, channel: 'stores',
                appType: 'store',
                staticVertical: raw.GridStaticImage || raw.gridStaticImage || '',
                staticHorizontal: raw.GridHorizontalStaticImage || raw.gridHorizontalStaticImage || '',
                staticHero: raw.HeroStaticImage || raw.heroStaticImage || '',
                staticLogo: raw.LogoStaticImage || raw.logoStaticImage || '',
                vertical: raw.GridImage || raw.gridImage || '',
                horizontal: raw.GridHorizontalImage || raw.gridHorizontalImage || '',
                hero: raw.HeroImage || raw.heroImage || '',
                logo: raw.LogoImage || raw.logoImage || '',
                disableGamepadControl: raw.DisableGamepadControl ?? raw.disableGamepadControl ?? false,
                isAdminLocked: raw.isAdminLocked || raw.IsAdminLocked || false,
                adminStoreBlocked: raw.adminStoreBlocked || raw.AdminStoreBlocked || false,
                steamForceAccountSelection: raw.steamForceAccountSelection || raw.SteamForceAccountSelection || false,
                adminLockReason: raw.adminLockReason || raw.AdminLockReason || '',
                assetQuery: raw.AssetQuery || raw.assetQuery || '',
                isAnimated: false,
            };
        }

        return {
            id, name: raw.Name || raw.name || '', url: raw.Url || raw.url || '', channel: 'media',
            launchCommand: raw.LaunchCommand || raw.launchCommand || '',
            appType: raw.Type || raw.type || raw.appType || 'browser', shareMode: raw.ShareMode || raw.shareMode || 'private',
            sharedFromOther: raw.IsSharedFromOtherUser || raw.isSharedFromOtherUser || false,
            sharedFromName: raw.SharedFromUserName || raw.sharedFromName || '',
            sharedWithUserId: raw.SharedWithUserId || raw.sharedWithUserId || '',
            sharedWithUserIds: raw.SharedWithUserIds || raw.sharedWithUserIds || [],
            sharedWithUserNames: raw.SharedWithUserNames || raw.sharedWithUserNames || [],
            ownerUserId: raw.OwnerUserId || raw.ownerUserId || '',
            staticVertical: raw.GridStaticImage || raw.gridStaticImage || raw.staticImageData || '',
            staticHorizontal: raw.GridHorizontalStaticImage || raw.gridHorizontalStaticImage || '',
            staticHero: raw.HeroStaticImage || raw.heroStaticImage || raw.staticHero || '',
            staticLogo: raw.LogoStaticImage || raw.logoStaticImage || raw.staticLogo || '',
            vertical: raw.GridImage || raw.gridImage || raw.imageData || '',
            horizontal: raw.GridHorizontalImage || raw.gridHorizontalImage || '',
            hero: raw.HeroImage || raw.heroImage || raw.hero || '', logo: raw.LogoImage || raw.logoImage || raw.logo || '',
            iconBase64: raw.IconBase64 || raw.iconBase64 || '',
            assetQuery: raw.AssetQuery || raw.assetQuery || '',
            disableGamepadControl: raw.DisableGamepadControl ?? raw.disableGamepadControl ?? false,
            mediaHistoryCategory: raw.MediaHistoryCategory || raw.mediaHistoryCategory || 'auto',
            isAnimated: raw.isAnimated || false,
        };
    }

    function _requiresStaticBeforeRender(channel, item) {
        if (channel !== 'games' && channel !== 'media') return false;
        return !!(item && item.isAnimated && item.vertical && !item.staticVertical);
    }

    function _requestStaticArtwork(channel, item) {
        if (!_requiresStaticBeforeRender(channel, item)) return;

        const key = `${channel}:${item.id}:GridStatic`;
        const req = _artworkRequests.get(key);
        if (req?.inFlight) return;

        const run = async () => {
            if (!_state.pendingArtwork[channel]?.has(item.id)) {
                _artworkRequests.delete(key);
                return;
            }

            const extractor = window.requestStaticFrameExtraction;
            if (typeof extractor !== 'function') {
                _artworkRequests.set(key, { inFlight: false });
                setTimeout(run, 450);
                return;
            }

            _artworkRequests.set(key, { inFlight: true });
            let ok = false;
            try {
                ok = await extractor({
                    gameId: item.id,
                    entityId: item.id,
                    src: item.vertical,
                    imageType: 'GridStatic'
                });
            } catch (_) {
                ok = false;
            }

            _artworkRequests.set(key, { inFlight: false });
            if (_state.pendingArtwork[channel]?.has(item.id)) {
                setTimeout(run, ok ? 3200 : 1600);
            }
        };

        setTimeout(run, 0);
    }

    function _visibleItems(channel, items, opts = {}) {
        if (channel !== 'games' && channel !== 'media') return items;

        const pending = _state.pendingArtwork[channel];
        pending.clear();

        const visible = [];
        items.forEach((item, index) => {
            item._pendingIndex = index;
            if (_requiresStaticBeforeRender(channel, item)) {
                item._silentPending = !!opts.silent;
                pending.set(item.id, item);
                _requestStaticArtwork(channel, item);
            } else {
                visible.push(item);
            }
        });
        return visible;
    }

    function _insertVisible(channel, item, preferredIndex = null, opts = {}) {
        let list = _state[channel].filter(i => i.id !== item.id);
        const index = Number.isInteger(preferredIndex)
            ? Math.max(0, Math.min(preferredIndex, list.length))
            : (list.length > 0 ? 1 : 0);

        list.splice(index, 0, item);
        if (list.length > 12) list.pop();

        _state[channel] = list;
        _state.featuredId[channel] = list[0]?.id ?? null;

        _notify(channel, { type: 'reset', items: list, silent: !!opts.silent });
        _notify('featured', { channel, id: _state.featuredId[channel], silent: !!opts.silent });
    }

    const mutations = {
        setBatch(channel, rawItems, opts = {}) {
            // Apenas repassa a lista mastigada pelo C# (que já tem max 12 itens)
            const items = _visibleItems(channel, (rawItems || []).map(r => _normalize(r, channel)), opts);
            _state[channel] = items;
            _state.featuredId[channel] = items[0]?.id ?? null;

            _notify(channel, { type: 'reset', items, silent: !!opts.silent, onRendered: opts.onRendered });
            _notify('featured', { channel, id: _state.featuredId[channel], silent: !!opts.silent });
        },

        addItem(channel, raw, opts = {}) {
            const item = _normalize(raw, channel);
            if (_requiresStaticBeforeRender(channel, item)) {
                item._silentPending = !!opts.silent;
                _state.pendingArtwork[channel]?.set(item.id, item);
                _requestStaticArtwork(channel, item);
                return;
            }

            _insertVisible(channel, item, null, opts);
        },

        addItems(channel, rawItems, opts = {}) {
            const visibleToInsert = [];
            (rawItems || []).forEach(raw => {
                const item = _normalize(raw, channel);
                if (_requiresStaticBeforeRender(channel, item)) {
                    item._silentPending = !!opts.silent;
                    _state.pendingArtwork[channel]?.set(item.id, item);
                    _requestStaticArtwork(channel, item);
                } else {
                    visibleToInsert.push(item);
                }
            });

            if (visibleToInsert.length === 0) return;

            let list = _state[channel].filter(existing =>
                !visibleToInsert.some(item => item.id === existing.id));
            const insertAt = list.length > 0 ? 1 : 0;
            list.splice(insertAt, 0, ...visibleToInsert);
            if (list.length > 12) list = list.slice(0, 12);

            _state[channel] = list;
            _state.featuredId[channel] = list[0]?.id ?? null;

            _notify(channel, { type: 'reset', items: list, silent: !!opts.silent });
            _notify('featured', { channel, id: _state.featuredId[channel], silent: !!opts.silent });
        },

        removeItem(channel, id) {
            const idx = _state[channel].findIndex(i => i.id === id);
            if (idx === -1) return;
            _state[channel].splice(idx, 1);

            if (_state.featuredId[channel] === id) {
                _state.featuredId[channel] = _state[channel][0]?.id ?? null;
                _notify('featured', { channel, id: _state.featuredId[channel] });
            }
            _notify(channel, { type: 'remove', id });
        },

        markNew(id) {
            if (!id) return;
            _state.newIds.add(id);
            ['games', 'media'].forEach(channel => {
                if (_state[channel].some(item => item.id === id || item.path === id || item.launchUrl === id || item.url === id)) {
                    _notify(channel, { type: 'refresh-new-state' });
                }
            });
        },

        trackOpened(id) {
            ['games', 'media'].forEach(channel => {
                const idx = _state[channel].findIndex(i => i.id === id);
                if (idx > -1) {
                    const item = _state[channel][idx];
                    _state[channel].splice(idx, 1);
                    _state[channel].unshift(item); 

                    _state.featuredId[channel] = item.id;
                    _notify(channel, { type: 'reorder', items: _state[channel] });
                    _notify('featured', { channel, id: item.id });
                }
            });
        },

        patchItem(channel, id, patch) {
            const item = _state[channel].find(i => i.id === id);
            const pending = _state.pendingArtwork[channel]?.get(id);
            if (!item && !pending) return;

            const normalizedPatch = {};
            const hasOwn = key => Object.prototype.hasOwnProperty.call(patch, key);
            const firstPresent = (...keys) => {
                const key = keys.find(hasOwn);
                return key == null ? undefined : (patch[key] ?? '');
            };
            if (patch.name || patch.Name) normalizedPatch.name = patch.name || patch.Name;
            if (hasOwn('id') || hasOwn('Id')) normalizedPatch.id = firstPresent('id', 'Id') || id;
            if (hasOwn('path') || hasOwn('Path')) normalizedPatch.path = firstPresent('path', 'Path');
            if (hasOwn('launchUrl') || hasOwn('LaunchUrl')) normalizedPatch.launchUrl = firstPresent('launchUrl', 'LaunchUrl');
            if (hasOwn('staticVertical') || hasOwn('staticImageData') || hasOwn('GridStaticImage')) {
                normalizedPatch.staticVertical = firstPresent('staticVertical', 'staticImageData', 'GridStaticImage');
            }
            if (hasOwn('staticHorizontal') || hasOwn('staticHorizontalImage') || hasOwn('GridHorizontalStaticImage')) {
                normalizedPatch.staticHorizontal = firstPresent('staticHorizontal', 'staticHorizontalImage', 'GridHorizontalStaticImage');
            }
            if (hasOwn('staticHero') || hasOwn('HeroStaticImage')) normalizedPatch.staticHero = firstPresent('staticHero', 'HeroStaticImage');
            if (hasOwn('staticLogo') || hasOwn('LogoStaticImage')) normalizedPatch.staticLogo = firstPresent('staticLogo', 'LogoStaticImage');
            if (hasOwn('vertical') || hasOwn('imageData') || hasOwn('GridImage')) normalizedPatch.vertical = firstPresent('vertical', 'imageData', 'GridImage');
            if (hasOwn('horizontal') || hasOwn('horizontalImage') || hasOwn('GridHorizontalImage')) normalizedPatch.horizontal = firstPresent('horizontal', 'horizontalImage', 'GridHorizontalImage');
            if (hasOwn('hero') || hasOwn('HeroImage')) normalizedPatch.hero = firstPresent('hero', 'HeroImage');
            const heroSource = firstPresent('heroSourceUrl', 'HeroSourceUrl');
            if (heroSource !== undefined) normalizedPatch.heroSourceUrl = heroSource;
            else if ('hero' in normalizedPatch && normalizedPatch.hero !== (item || pending).hero) normalizedPatch.heroSourceUrl = '';
            if (hasOwn('logo') || hasOwn('LogoImage')) normalizedPatch.logo = firstPresent('logo', 'LogoImage');
            if (hasOwn('iconBase64') || hasOwn('IconBase64')) normalizedPatch.iconBase64 = firstPresent('iconBase64', 'IconBase64');
            if (patch.assetQuery || patch.AssetQuery) normalizedPatch.assetQuery = patch.assetQuery || patch.AssetQuery;
            if (patch.url || patch.Url) normalizedPatch.url = patch.url || patch.Url;
            if (hasOwn('launchCommand') || hasOwn('LaunchCommand')) normalizedPatch.launchCommand = firstPresent('launchCommand', 'LaunchCommand');
            if (hasOwn('trailerSource') || hasOwn('TrailerSource')) normalizedPatch.trailerSource = firstPresent('trailerSource', 'TrailerSource');
            if (hasOwn('trailerType') || hasOwn('TrailerType')) normalizedPatch.trailerType = firstPresent('trailerType', 'TrailerType');
            if (hasOwn('totalPlaytimeMinutes') || hasOwn('TotalPlaytimeMinutes')) normalizedPatch.totalPlaytimeMinutes = Number(firstPresent('totalPlaytimeMinutes', 'TotalPlaytimeMinutes')) || 0;
            if (hasOwn('lastSessionMinutes') || hasOwn('LastSessionMinutes')) normalizedPatch.lastSessionMinutes = Number(firstPresent('lastSessionMinutes', 'LastSessionMinutes')) || 0;
            if (hasOwn('lastPlayed') || hasOwn('LastPlayed')) normalizedPatch.lastPlayed = firstPresent('lastPlayed', 'LastPlayed');
            if (hasOwn('hasBeenPlayed') || hasOwn('HasBeenPlayed')) normalizedPatch.hasBeenPlayed = !!firstPresent('hasBeenPlayed', 'HasBeenPlayed');
            if (hasOwn('isAnimated') || hasOwn('IsAnimated')) normalizedPatch.isAnimated = !!firstPresent('isAnimated', 'IsAnimated');
            if (patch.disableGamepadControl != null || patch.DisableGamepadControl != null) normalizedPatch.disableGamepadControl = patch.disableGamepadControl ?? patch.DisableGamepadControl;
            if (patch.mediaHistoryCategory || patch.MediaHistoryCategory) normalizedPatch.mediaHistoryCategory = patch.mediaHistoryCategory || patch.MediaHistoryCategory;
            if (patch.isAdminLocked != null || patch.IsAdminLocked != null) normalizedPatch.isAdminLocked = patch.isAdminLocked ?? patch.IsAdminLocked;
            if (patch.adminStoreBlocked != null || patch.AdminStoreBlocked != null) normalizedPatch.adminStoreBlocked = patch.adminStoreBlocked ?? patch.AdminStoreBlocked;
            if (patch.steamForceAccountSelection != null || patch.SteamForceAccountSelection != null) normalizedPatch.steamForceAccountSelection = patch.steamForceAccountSelection ?? patch.SteamForceAccountSelection;
            if (patch.shareMode || patch.ShareMode) normalizedPatch.shareMode = patch.shareMode || patch.ShareMode;
            if (patch.sharedWithUserIds || patch.SharedWithUserIds) normalizedPatch.sharedWithUserIds = patch.sharedWithUserIds || patch.SharedWithUserIds;
            if (patch.sharedWithUserNames || patch.SharedWithUserNames) normalizedPatch.sharedWithUserNames = patch.sharedWithUserNames || patch.SharedWithUserNames;

            const target = item || pending;
            Object.assign(target, normalizedPatch);

            const nextId = target.id || id;
            if (item && nextId !== id) {
                if (_state.featuredId[channel] === id) _state.featuredId[channel] = nextId;
                if (_state.newIds.has(id)) {
                    _state.newIds.delete(id);
                    _state.newIds.add(nextId);
                }
                const artwork = _state.pendingArtwork[channel];
                if (artwork?.has(id)) {
                    artwork.set(nextId, artwork.get(id));
                    artwork.delete(id);
                }
            }

            if (!item && pending) {
                if (_requiresStaticBeforeRender(channel, pending)) {
                    _requestStaticArtwork(channel, pending);
                    return;
                }

                _state.pendingArtwork[channel].delete(id);
                const preferredIndex = Number.isInteger(pending._pendingIndex) ? pending._pendingIndex : null;
                delete pending._pendingIndex;
                const silent = !!pending._silentPending;
                delete pending._silentPending;
                _insertVisible(channel, pending, preferredIndex, { silent });
                window._navMenuDataChanged?.(channel);
                return;
            }

            _notify(channel, { type: 'update', id, patch: normalizedPatch });
        },

        clearNewIds() {
            _state.newIds.clear();
            ['games', 'media'].forEach(channel => _notify(channel, { type: 'refresh-new-state' }));
        },
    };

    function subscribe(channel, fn) {
        if (!_subscribers.has(channel)) _subscribers.set(channel, []);
        _subscribers.get(channel).push(fn);
        return () => {
            const arr = _subscribers.get(channel);
            const i = arr.indexOf(fn);
            if (i > -1) arr.splice(i, 1);
        };
    }

    const queries = {
        getItems: (channel) => [..._state[channel]],
        getFeaturedId: (channel) => _state.featuredId[channel],
        isNew: (id) => _state.newIds.has(id),
        getItem: (channel, id) => _state[channel].find(i => i.id === id),
        hasItem: (channel, id) => _state[channel].some(i => i.id === id),
        isArtworkPending: (channel, id) => !!_state.pendingArtwork[channel]?.has(id),
    };

    return { mutations, subscribe, queries };
})();
