    // ── Renderização Central ──────────────────────────────────────────────────
    function _clearProfileOverviewCarousel() {
        if (!_profileOverviewCarouselTimer) return;
        clearTimeout(_profileOverviewCarouselTimer);
        _profileOverviewCarouselTimer = 0;
    }

    function _persistProfileOverviewCarousel(kind = '') {
        try {
            localStorage.setItem('doorpi.profile.hero.paused', _profileOverviewCarouselPaused ? '1' : '0');
            if (kind) localStorage.setItem('doorpi.profile.hero.kind', kind);
        } catch (_) {}
    }

    function _renderProfileWithTransition(direction = 'forward', focusIndex = _contentIdx) {
        _profileTabTransitionDirection = direction;
        const hadTopbarFocus = _topbarFocus;
        const update = () => {
            if (!window.isNavMenuOpen || CATS[_catIdx]?.id !== 'profile') return;
            _renderContent('profile');
            _contentIdx = Math.max(0, Math.min(_contentItems.length - 1, focusIndex));
            if (!hadTopbarFocus) {
                _setTopbarFocus(false);
                _updateContentFocus();
            }
        };
        const reduceMotion = window.matchMedia?.('(prefers-reduced-motion: reduce)')?.matches;
        if (!reduceMotion && typeof document.startViewTransition === 'function') {
            document.documentElement.dataset.profileTransition = direction;
            try {
                const transition = document.startViewTransition(update);
                transition.finished.finally(() => {
                    delete document.documentElement.dataset.profileTransition;
                });
                return;
            } catch (_) {
                delete document.documentElement.dataset.profileTransition;
            }
        }
        update();
    }

    function _scheduleProfileOverviewCarousel(highlightCount) {
        _clearProfileOverviewCarousel();
        if (highlightCount < 2 || _profileSubView || _profileOverviewCarouselPaused ||
            window.matchMedia?.('(prefers-reduced-motion: reduce)')?.matches) return;
        _profileOverviewCarouselTimer = setTimeout(() => {
            _profileOverviewCarouselTimer = 0;
            if (!window.isNavMenuOpen || CATS[_catIdx]?.id !== 'profile' || _profileSubView || document.hidden) return;
            _profileOverviewAdvance?.(1, true);
        }, 8000);
    }

    function _renderContent(id) {
        const body = document.getElementById('navContentBody');
        if (!body) return;
        const startup = id === 'settings' && _settingsSubView === 'system' && _systemSubView === 'startup';
        if (startup && body.querySelector('#startupSettings')) return;
        if (id === 'settings' && _settingsSubView === 'personalization' &&
            body.querySelector('#personalizationPanel')) return;
        if (id !== 'profile' || _profileSubView) {
            _clearProfileOverviewCarousel();
            _profileOverviewAdvance = null;
        }
        _overlay?.classList.toggle('settings-ambient-active', id === 'settings');
        const header = document.getElementById('navHeaderWrap');
        if (id === 'settings' && header) header.style.display = startup || ['account', 'personalization', 'themes'].includes(_settingsSubView) ? 'none' : 'block';
        body.classList.toggle('profile-showcase-active', id === 'profile' && _profileSubView !== 'history');
        body.classList.toggle('settings-home-active', id === 'settings' && !_settingsSubView);
        body.classList.toggle('theme-settings-active', id === 'settings' && _settingsSubView === 'themes');
        body.classList.toggle('personalization-active', id === 'settings' && _settingsSubView === 'personalization');
        body.classList.toggle('storage-management-active', id === 'settings' && _settingsSubView === 'system' && _systemSubView === 'storage');

        switch (id) {
            case 'games':
            case 'media':
                _contentItems = [];
                _attachDualPane(body);
                _switchDualPane(id);
                break;
            case 'settings':
                _contentItems = [];
                _detachDualPane(body);
                body.innerHTML = '';
                _renderSettings(body);
                break;
            case 'profile':
                _contentItems = [];
                _detachDualPane(body);
                body.innerHTML = '';
                if (_profileSubView === 'history') _renderProfileHistory(body);
                else _renderProfile(body);
                break;
        }
    }

    // ── Vitrine de Perfil ─────────────────────────────────────────────────────
    function _ensureUnifiedProfileStyles() {
        if (document.getElementById('doorpiUnifiedProfileStyles')) return;
        const style = document.createElement('style');
        style.id = 'doorpiUnifiedProfileStyles';
        style.textContent = __doorpiCss("injected-styles/nav-menu/doorpi-unified-profile-styles.css");
        document.head.appendChild(style);
    }

    function _openProfileEditor() {
        _catIdx = CATS.findIndex(cat => cat.id === 'settings');
        _settingsSubView = 'account';
        document.querySelectorAll('.nav-cat-item').forEach((el, i) => el.classList.toggle('active', i === _catIdx));
        _updateTopbarFocusVisual();
        _contentIdx = 0;
        const headerWrap = document.getElementById('navHeaderWrap');
        if (headerWrap) headerWrap.style.display = 'block';
        document.getElementById('navContentTitle').textContent = CATS[_catIdx].label;
        document.getElementById('navContentSub').textContent = _subtitle('settings');
        _renderContent('settings');
        const back = document.getElementById('setBack');
        if (back) back.dataset.returnToProfile = 'true';
        _setTopbarFocus(false);
    }

    function _profileLibraryRanking(games) {
        // Mirror the host's catalog identities. Display names may change freely.
        const history = (_menuData.history || []).filter(item => item?.Name);
        const items = [...history, ...games.filter(item => item?.Name)];
        const gameTotals = new Map(), links = new Map(), byHistory = new Map(), legacyMinutes = new Map();
        const steamForIgdb = new Map();
        const historySet = new Set(history);
        // A shortcut can outlive its executable. Prefer the statistics generation to the slot.
        const localId = item => item.StatisticsKey || item.LibraryGameKey || item.Id;
        function steamId(item) {
            if (item.SteamAppId > 0) return Number(item.SteamAppId);
            if (item.EmulatorId || item.RomPath || item.Source?.toLowerCase() === 'emulator') return 0;
            const command = String(item.LaunchCommand || '').trim() || item.LaunchUrl || '';
            const app = Number(command.match(/^steam:\/\/(?:run|rungameid)\/(\d+)(?:\/|$)/i)?.[1]) || 0;
            const local = Number(item.LocalSteamAppId) || 0;
            return app && local && app !== local ? 0 : app || local;
        }
        function catalogKey(item) {
            const steam = steamId(item);
            if (steam > 0) return 'steam:' + steam;
            return item.IgdbId > 0 ? steamForIgdb.get(item.IgdbId) || 'igdb:' + item.IgdbId : '';
        }
        const legacyName = item => String(item.Name).trim().toLowerCase();
        const target = item => item.RomPath || item.LaunchCommand || item.LaunchUrl || item.Path;
        function record(map, id, key) {
            if (id && key) map.set(id, map.has(id) && map.get(id) !== key ? null : key);
        }
        // Only a host record carrying both IDs can connect catalogs. Ambiguous editions stay apart.
        for (const item of items) {
            const steam = steamId(item);
            if (item.IgdbId > 0 && steam > 0) record(steamForIgdb, item.IgdbId, 'steam:' + steam);
        }
        for (const item of items) {
            const key = catalogKey(item);
            record(links, localId(item), key);
            if (key && !localId(item) && !target(item)) {
                const name = legacyName(item);
                legacyMinutes.set(name,Math.max(legacyMinutes.get(name) || 0,Number(item.TotalPlaytimeMinutes) || 0));
            }
        }
        function identity(item) {
            const key = catalogKey(item), id = localId(item);
            if (key || links.get(id)) return key || links.get(id);
            if (id) return 'local:' + id;
            if (target(item)) return 'path:' + String(target(item)).toLowerCase();
            // An old unkeyed shadow may be suppressed, but its minutes never become Steam minutes.
            const name = legacyName(item);
            return legacyMinutes.get(name) >= item.TotalPlaytimeMinutes ? '' : 'name:' + name;
        }
        for (const item of items) {
            const key = identity(item);
            if (!key) continue;
            if (historySet.has(item) && (!byHistory.has(key) || item.LibraryGameKey && !byHistory.get(key).LibraryGameKey))
                byHistory.set(key,item);
            if (!(Number(item.TotalPlaytimeMinutes) >= 1)) continue;
            const previous = gameTotals.get(key);
            if (!previous || Number(item.TotalPlaytimeMinutes) > Number(previous.TotalPlaytimeMinutes)) gameTotals.set(key,item);
        }
        return {gameTotals,identity,byHistory};
    }

    function _renderProfile(body) {
        _ensureUnifiedProfileStyles();
        // Read the visual package's preferred entry before building an expensive overview.
        const probe = document.createElement('div');
        probe.className = 'nav-unified-profile';
        body.append(probe);
        const entry = getComputedStyle(probe).getPropertyValue('--profile-entry').trim() || 'standard';
        const gamesFirst = entry === 'games';
        probe.remove();
        if (gamesFirst && !_profileSubView) {
            _profileSubView = 'gaming';
            _steamView().openGame = null;
        }
        const prof = _menuData.user || {};
        const games = _menuData.games || [];
        const {gameTotals, identity, byHistory} = _profileLibraryRanking(games);
        const gameHistory = [...gameTotals.values()];
        const mediaHistory = (_menuData.mediaHistory || []).filter(item => item?.ContentTitle && !item.PermanentlyExcluded && Number(item.TotalPlaybackSeconds) >= 1);
        const mediaApps = _menuData.media || [];
        const tab = ['gaming', 'film-series', 'streaming', 'music', 'catalog'].includes(_profileSubView) ? _profileSubView : 'overview';
        const trackingEnabled = prof.ApplicationHistoryEnabled !== false && prof.applicationHistoryEnabled !== false;

        const fmtSeconds = value => {
            const total = Math.max(0, Math.round(Number(value) || 0));
            if (total < 60) return total ? '< 1 min' : '--';
            const hours = Math.floor(total / 3600);
            const minutes = Math.floor((total % 3600) / 60);
            if (!hours) return `${minutes} min`;
            return `${hours}h ${String(minutes).padStart(2, '0')}min`;
        };
        const gamingTime = () => {
            const minutes = new Map([...gameTotals].map(([id,game])=>[id,Number(game.TotalPlaytimeMinutes)||0]));
            for (const game of _steamView().games) {
                const id = 'steam:'+game.AppId;
                minutes.set(id,Math.max(minutes.get(id)||0,game.PlaytimeMinutes||0));
            }
            return fmtSeconds([...minutes.values()].reduce((sum,value)=>sum+value,0)*60);
        };
        if (_profileSubView === 'catalog') {
            _renderProfileCatalog(body, gameTotals, fmtSeconds, entry);
            return;
        }
        if (_profileSubView === 'gaming') {
            const library = new Map(gameTotals);
            for (const item of [...games,...(_menuData.history || [])]) {
                if (!item?.Name) continue;
                const key = identity(item);
                if (!key) continue;
                const entry = library.get(key);
                if (!entry) library.set(key,item);
                else if ((Date.parse(item.LastPlayed)||0) > (Date.parse(entry.LastPlayed)||0))
                    library.set(key,{...entry,LastPlayed:item.LastPlayed});
            }
            for (const [key,item] of library) {
                if (byHistory.has(key)) library.set(key,{...item,profileHistory:byHistory.get(key)});
            }
            _renderProfileGames(body,library,fmtSeconds,entry);
            return;
        }
        const relDate = value => {
            const time = new Date(value || 0).getTime();
            if (!Number.isFinite(time) || time <= 0) return '';
            const days = Math.max(0, Math.floor((Date.now() - time) / 86400000));
            if (days === 0) return _t('today', 'hoje');
            if (days === 1) return _t('yesterday', 'ontem');
            if (days < 7) return `há ${days} dias`;
            return new Date(time).toLocaleDateString();
        };
        const isToday = value => {
            const date = new Date(value || 0);
            if (!Number.isFinite(date.getTime()) || date.getTime() <= 0) return false;
            const now = new Date();
            return date.getFullYear() === now.getFullYear() &&
                date.getMonth() === now.getMonth() &&
                date.getDate() === now.getDate();
        };
        const nowForTodayKey = new Date();
        const todayKey = `${nowForTodayKey.getFullYear()}-${String(nowForTodayKey.getMonth() + 1).padStart(2,'0')}-${String(nowForTodayKey.getDate()).padStart(2,'0')}`;
        const appFor = id => mediaApps.find(app => String(app.Id || app.id || '').toLowerCase() === String(id || '').toLowerCase()) || {};
        const appName = id => appFor(id).Name || mediaHistory.find(item => item.AppId === id)?.AppName || id || 'Doorpi';
        const appArt = app => app.HeroStaticImage || app.HeroImage || app.GridHorizontalStaticImage || app.GridHorizontalImage || app.GridStaticImage || app.GridImage || '';
        const appThumb = app => app.GridHorizontalStaticImage || app.GridHorizontalImage || app.HeroStaticImage || app.HeroImage || app.GridStaticImage || app.GridImage || '';
        const gameArt = item => item?.ProfileBannerLocalImage || item?.ProfileBannerImageUrl || item?.HistoryHorizontalLocalImage || item?.GridHorizontalStaticImage || item?.GridHorizontalImage || item?.HistoryHorizontalImageUrl || item?.GridStaticImage || item?.GridImage || '';
        const mediaArtChain = item => [...new Set([
            item?.ArtworkLocalUrl,
            item?.ArtworkRemoteUrl,
            appThumb(appFor(item?.AppId))
        ].filter(Boolean))];
        const isEpisode = item => String(item?.Category || '').toLowerCase() !== 'music' &&
            (String(item?.ContentType || '').toLowerCase() === 'episode' ||
             !!(item?.SeriesTitle && item.SeriesTitle !== item.ContentTitle));
        const mediaPrimaryTitle = item => isEpisode(item)
            ? (item?.SeriesTitle || item?.ContentTitle || appName(item?.AppId))
            : (item?.ContentTitle || item?.SeriesTitle || appName(item?.AppId));
        const mediaSecondaryTitle = item => {
            if (!isEpisode(item)) return '';
            if (item?.ContentTitle && item.ContentTitle !== mediaPrimaryTitle(item)) return item.ContentTitle;
            const episode = item?.EpisodeNumber ? `${_t('navEpisodeShort','Ep.')} ${item.EpisodeNumber}` : '';
            return [item?.SeasonTitle, episode].filter(Boolean).join(' · ');
        };
        const isLiveActivity = item => String(item?.Category || '').toLowerCase() === 'live' ||
            ['twitch', 'kick'].includes(String(item?.AppId || '').toLowerCase());
        const mediaActivityLabel = item => {
            if (!item) return '';
            if (String(item.Category || '').toLowerCase() === 'music') {
                return [item.ContentTitle, item.CreatorName, appName(item.AppId)].filter(Boolean).join(' · ');
            }
            if (isLiveActivity(item)) {
                const creator = String(item.CreatorName || '').trim();
                return creator
                    ? `${_t('navWatchedCreator','Assistiu')} ${creator} · ${appName(item.AppId)}`
                    : appName(item.AppId);
            }
            return [mediaPrimaryTitle(item), mediaSecondaryTitle(item), appName(item.AppId)]
                .filter(Boolean)
                .join(' · ');
        };
        const filmHighlightMeta = group => {
            if (!group) return '';
            const lastEpisode = isEpisode(group.latest) ? mediaSecondaryTitle(group.latest) : '';
            const watched = `${fmtSeconds(group.seconds)} ${_t('navProfileTotalSuffix','no total')}`;
            return lastEpisode
                ? `${_t('navLastEpisode','Último episódio')}: ${lastEpisode} · ${watched}`
                : watched;
        };
        const artImage = (chain, lazy = false, fallbackLabel = '', imageClass = '') => {
            const candidates = Array.isArray(chain) ? chain.filter(Boolean) : [];
            const fallback = `<span class="nav-unified-art-fallback"><span>${_esc(fallbackLabel || 'Doorpi')}</span></span>`;
            if (!candidates.length) return fallback;
            const fallbacks = encodeURIComponent(JSON.stringify(candidates.slice(1)));
            return `${fallback}<img${imageClass ? ` class="${_esc(imageClass)}"` : ''} src="${_esc(candidates[0])}" data-art-fallbacks="${_esc(fallbacks)}"${lazy ? ' loading="lazy" decoding="async"' : ''} alt="" />`;
        };
        const mediaSeconds = mediaHistory.reduce((sum, item) => sum + (Number(item.TotalPlaybackSeconds) || 0), 0);
        const films = mediaHistory.filter(item => item.Category === 'film-series');
        const streams = mediaHistory.filter(item => item.Category === 'live' || item.Category === 'video');
        const music = mediaHistory.filter(item => item.Category === 'music');
        const groupPlatforms = entries => [...entries.reduce((map, item) => {
            const key = item.AppId || 'unknown';
            const current = map.get(key) || { id:key, seconds:0, entries:[] };
            current.seconds += Number(item.TotalPlaybackSeconds) || 0;
            current.entries.push(item);
            map.set(key, current);
            return map;
        }, new Map()).values()].sort((a,b) => b.seconds - a.seconds);
        const groupFilmTitles = entries => [...entries.reduce((map, item) => {
            const title = mediaPrimaryTitle(item);
            // Content identity spans services: the same movie or series must not
            // be counted separately just because it was watched in another app.
            const key = title.normalize('NFD').replace(/[\u0300-\u036f]/g, '').trim().toLocaleLowerCase();
            const current = map.get(key) || { title, seconds:0, entries:[], latest:null, platforms:new Set() };
            current.seconds += Number(item.TotalPlaybackSeconds) || 0;
            current.entries.push(item);
            current.platforms.add(appName(item.AppId));
            if (!current.latest || new Date(item.LastPlayed || 0) > new Date(current.latest.LastPlayed || 0)) current.latest = item;
            map.set(key, current);
            return map;
        }, new Map()).values()].sort((a,b) => b.seconds - a.seconds);
        const mostPlayedGame = [...gameHistory].sort((a,b) => Number(b.TotalPlaytimeMinutes) - Number(a.TotalPlaytimeMinutes))[0];
        const latestGame = [...gameHistory].sort((a,b) => new Date(b.LastPlayed || 0) - new Date(a.LastPlayed || 0))[0];
        const latestMedia = [...mediaHistory].sort((a,b) => new Date(b.LastPlayed || 0) - new Date(a.LastPlayed || 0))[0];
        const filmPlatform = groupPlatforms(films)[0];
        const streamPlatform = groupPlatforms(streams)[0];

        const gameHighlight = mostPlayedGame ? {
            kind:'gaming',
            kicker:_t('navGamingHighlight','Destaque em jogos'),
            title:mostPlayedGame.Name,
            meta:`${fmtSeconds(Number(mostPlayedGame.TotalPlaytimeMinutes) * 60)} ${_t('navProfileTotalSuffix','no total')}`,
            art:gameArt(mostPlayedGame),
            artChain:[gameArt(mostPlayedGame)].filter(Boolean),
            appId:''
        } : null;
        const topFilm = groupFilmTitles(films)[0];
        const filmHighlight = topFilm?.latest ? (() => {
            const chain = mediaArtChain(topFilm.latest);
            return {
                kind:'film-series',
                kicker:_t('navMostWatched','Mais assistido'),
                title:topFilm.title,
                meta:filmHighlightMeta(topFilm),
                art:chain[0] || appArt(appFor(filmPlatform.id)),
                artChain:chain,
                appId:filmPlatform.id
            };
        })() : null;
        const streamCreatorGroups = [...streams.reduce((map,item) => {
            const label = (item.CreatorName || item.ContentTitle || '').trim();
            const key = label.toLocaleLowerCase();
            if (label) {
                const current = map.get(key) || { label, seconds:0, entries:[] };
                current.seconds += Number(item.TotalPlaybackSeconds || 0);
                current.entries.push(item);
                map.set(key, current);
            }
            return map;
        }, new Map()).values()].sort((a,b) => b.seconds - a.seconds);
        const favoriteCreator = streamCreatorGroups[0];
        const favoriteCreatorEntry = favoriteCreator ? favoriteCreator.entries
            .sort((a,b) => {
                const aHasContentArt = !!(a.ArtworkLocalUrl || a.ArtworkRemoteUrl);
                const bHasContentArt = !!(b.ArtworkLocalUrl || b.ArtworkRemoteUrl);
                if (aHasContentArt !== bHasContentArt) return bHasContentArt - aHasContentArt;
                return new Date(b.LastPlayed || 0) - new Date(a.LastPlayed || 0);
            })[0] : null;
        const streamHighlight = favoriteCreator && favoriteCreatorEntry ? (() => {
            const chain = mediaArtChain(favoriteCreatorEntry);
            return {
                kind:'streaming',
                kicker:_t('navMostWatched','Mais assistido'),
                title:favoriteCreator.label,
                meta:`${fmtSeconds(favoriteCreator.seconds)} ${_t('navProfileTotalSuffix','no total')}`,
                art:chain[0] || appArt(appFor(favoriteCreatorEntry.AppId)),
                artChain:chain,
                appId:favoriteCreatorEntry.AppId,
                channelHub:String(favoriteCreatorEntry.AppId || '').toLowerCase() === 'twitch' &&
                    String(favoriteCreatorEntry.ArtworkSource || '').toLowerCase() === 'channel-avatar',
                hubBackdrop:appArt(appFor(favoriteCreatorEntry.AppId))
            };
        })() : null;
        const musicArtistGroups = [...music.reduce((map,item) => {
            const label = (item.CreatorName || item.ContentTitle || '').trim();
            if (label) map.set(label, (map.get(label) || 0) + Number(item.TotalPlaybackSeconds || 0));
            return map;
        }, new Map()).entries()].sort((a,b) => b[1] - a[1]);
        const topMusicArtist = musicArtistGroups[0];
        const topMusicEntry = topMusicArtist ? music
            .filter(item => (item.CreatorName || item.ContentTitle || '').trim() === topMusicArtist[0])
            .sort((a,b) => new Date(b.LastPlayed || 0) - new Date(a.LastPlayed || 0))[0] : null;
        const musicHighlight = topMusicArtist && topMusicEntry ? (() => {
            const chain = mediaArtChain(topMusicEntry);
            return {
                kind:'music',
                kicker:_t('navMostListened','Mais ouvido'),
                title:topMusicArtist[0],
                meta:`${fmtSeconds(topMusicArtist[1])} ${_t('navProfileTotalSuffix','no total')}`,
                art:chain[0] || appArt(appFor(topMusicEntry.AppId)),
                artChain:chain,
                appId:topMusicEntry.AppId
            };
        })() : null;
        const overviewHighlights = [gameHighlight, filmHighlight, streamHighlight, musicHighlight].filter(Boolean);

        let hero = {
            kicker:_t('navProfileEmptyKicker','Seu perfil'),
            title:_t('navProfileEmptyTitle','Nenhuma atividade registrada'),
            meta:_t('navProfileEmptyHint','Jogue ou assista para começar'),
            art:'', appId:'', isEmpty:true
        };
        let rows = [];
        let stats = [];
        let sectionTitle = _t('navTodayActivity', 'Atividade de hoje');
        const gameRows = gameHistory.map(item => ({ title:item.Name, sub:_t('navGames','Jogos'), seconds:Number(item.TotalPlaytimeMinutes) * 60, recentSeconds:Number(item.LastSessionMinutes) * 60, date:item.LastPlayed, artChain:[gameArt(item)].filter(Boolean), platform:_t('navGames','Jogos') }));
        const mediaRows = entries => entries.map(item => ({
            title:mediaPrimaryTitle(item),
            sub:item.Category === 'music'
                ? [item.CreatorName, item.AlbumTitle, appName(item.AppId)].filter(Boolean).join(' · ')
                : isEpisode(item)
                ? [mediaSecondaryTitle(item), appName(item.AppId)].filter(Boolean).join(' · ')
                : [item.CreatorName, appName(item.AppId)].filter(Boolean).join(' · '),
            seconds:Number(item.TotalPlaybackSeconds),
            recentSeconds:isToday(item.LastPlayed) && String(item.DailyPlaybackDate || '') === todayKey
                ? Number(item.DailyPlaybackSeconds)
                : 0,
            date:item.LastPlayed,
            artChain:mediaArtChain(item),
            platform:appName(item.AppId),
            source:item
        }));
        const filmRows = groupFilmTitles(films).map(group => ({
            title:group.title,
            sub:[isEpisode(group.latest) ? mediaSecondaryTitle(group.latest) : '', appName(group.latest?.AppId)].filter(Boolean).join(' · '),
            seconds:group.seconds,
            date:group.latest?.LastPlayed,
            artChain:mediaArtChain(group.latest),
            platform:appName(group.latest?.AppId),
            source:group.latest
        }));
        const streamRows = [...streams.reduce((map, item) => {
            const title = String(item.CreatorName || item.ContentTitle || appName(item.AppId)).trim();
            const key = title.toLocaleLowerCase();
            const current = map.get(key) || { title, seconds:0, date:item.LastPlayed, latest:item, platforms:new Set() };
            current.seconds += Number(item.TotalPlaybackSeconds) || 0;
            current.platforms.add(appName(item.AppId));
            if (new Date(item.LastPlayed || 0) > new Date(current.date || 0)) {
                current.date = item.LastPlayed;
                current.latest = item;
            }
            map.set(key, current);
            return map;
        }, new Map()).values()].map(item => ({
            ...item,
            sub:[...item.platforms].join(' · '),
            platform:appName(item.latest?.AppId),
            source:item.latest,
            artChain:mediaArtChain(item.latest)
        }));
        const musicRows = mediaRows(music);

        if (tab === 'film-series') {
            if (filmHighlight) hero = filmHighlight;
            rows = filmRows.sort((a,b) => b.seconds - a.seconds);
            sectionTitle = _t('navMostWatchedTitles', 'Mais assistidos');
            stats = [
                [_t('navWatchTime','Tempo assistido'), fmtSeconds(films.reduce((s,i) => s + Number(i.TotalPlaybackSeconds || 0), 0))],
                [_t('navTitlesWatched','Séries/filmes assistidos'), String(groupFilmTitles(films).length)],
                [_t('navFavoritePlatform','Plataforma principal'), filmPlatform ? appName(filmPlatform.id) : '--', true]
            ];
        } else if (tab === 'streaming') {
            if (streamHighlight) hero = streamHighlight;
            rows = streamRows.sort((a,b) => b.seconds - a.seconds);
            sectionTitle = _t('navMostWatchedCreators', 'Mais assistidos');
            stats = [
                [_t('navWatchTime','Tempo assistido'), fmtSeconds(streams.reduce((s,i) => s + Number(i.TotalPlaybackSeconds || 0), 0))],
                [_t('navCreatorsWatched','Criadores acompanhados'), String(new Set(streams.map(i => i.CreatorName).filter(Boolean)).size)],
                [_t('navFavoritePlatform','Plataforma principal'), streamPlatform ? appName(streamPlatform.id) : '--', true]
            ];
        } else if (tab === 'music') {
            if (musicHighlight) hero = musicHighlight;
            rows = musicRows.sort((a,b) => b.seconds - a.seconds);
            sectionTitle = _t('navMostListenedTracks', 'Mais ouvidos');
            stats = [
                [_t('navListeningTime','Tempo ouvido'), fmtSeconds(music.reduce((s,i) => s + Number(i.TotalPlaybackSeconds || 0), 0))],
                [_t('navTracksListened','Faixas ouvidas'), String(new Set(music.map(i => `${i.ContentTitle}\u001f${i.CreatorName}`)).size)],
                [_t('navMostListenedArtist','Artista mais ouvido'), topMusicArtist?.[0] || '--', true]
            ];
        } else {
            if (overviewHighlights.length) {
                if (_profileOverviewCarouselPaused && _profileOverviewStoredKind) {
                    const storedIndex = overviewHighlights.findIndex(item => item.kind === _profileOverviewStoredKind);
                    if (storedIndex >= 0) _profileOverviewHeroIndex = storedIndex;
                }
                _profileOverviewHeroIndex %= overviewHighlights.length;
                hero = overviewHighlights[_profileOverviewHeroIndex];
            }
            rows = [...gameRows, ...mediaRows(mediaHistory)]
                .filter(item => isToday(item.date))
                .map(item => ({ ...item, seconds:Math.max(0, Number(item.recentSeconds) || 0) }))
                .sort((a,b) => new Date(b.date || 0) - new Date(a.date || 0));
            const latestGameToday = isToday(latestGame?.LastPlayed) ? latestGame : null;
            const latestMediaToday = isToday(latestMedia?.LastPlayed) ? latestMedia : null;
            const latestIsMedia = new Date(latestMediaToday?.LastPlayed || 0) > new Date(latestGameToday?.LastPlayed || 0);
            stats = [
                [_t('navGamingTime'), gamingTime()],
                [_t('navWatchTime','Tempo assistido'), fmtSeconds(mediaSeconds)],
                [_t('navLastActivity','Última atividade'), (latestIsMedia ? mediaActivityLabel(latestMediaToday) : latestGameToday?.Name) || '--', true]
            ];
        }

        const accentByApp = { youtube:'255,68,68', netflix:'229,9,20', twitch:'145,70,255', kick:'83,252,24', disneyplus:'63,117,255', primevideo:'0,168,225', appletv:'235,235,240', max:'116,63,255', crunchyroll:'244,117,33' };
        const accentForHero = item => accentByApp[item?.appId] || (item?.kind === 'music' || tab === 'music' ? '52,211,120' : item?.kind === 'gaming' || tab === 'gaming' ? '92,154,255' : '110,156,255');
        const accent = accentForHero(hero);
        const applyChannelBackdrop = (element, item) => {
            if (!element) return;
            const backdrop = item?.channelHub ? String(item.hubBackdrop || '').trim() : '';
            if (backdrop) element.style.setProperty('--twitch-channel-backdrop', `url(${JSON.stringify(backdrop)})`);
            else element.style.removeProperty('--twitch-channel-backdrop');
        };
        const tabs = [
            ...(gamesFirst ? [] : [['overview', _t('navProfileOverview','Visão geral')]]),
            ['gaming', _t('navGames','Jogos')],
            ['film-series', _t('navFilmsSeries','Filmes e séries')],
            ['streaming', _t('navStreamingVideos','Ao vivo e vídeos')],
            ['music', _t('navMusic','Música')],
            ['catalog', _t('navIgdbLinks','Vínculos IGDB')]
        ];
        if ((entry === 'cards' || entry === 'standard') && tab === 'overview') {
            _renderProfileCards(body, tabs, gameTotals, fmtSeconds, rows, [
                ['film-series', filmHighlight], ['streaming', streamHighlight], ['music', musicHighlight]
            ], trackingEnabled, entry === 'standard');
            return;
        }
        const rowHtml = rows.map((item, index) => `
            <div class="nav-unified-row${index === 0 ? ' is-current' : ''}" data-profile-recent-index="${index}"${item.source ? ` data-media-history="true" data-media-history-app-id="${_esc(item.source.AppId)}" data-media-history-title="${_esc(item.source.ContentTitle)}" data-media-history-creator="${_esc(item.source.CreatorName || '')}" data-media-history-category="${_esc(item.source.Category || '')}" data-media-history-series-title="${_esc(item.source.SeriesTitle || '')}"` : ''} role="option" aria-selected="${index === 0 ? 'true' : 'false'}">
                <span class="nav-unified-row-art">${artImage(item.artChain, true, item.platform)}</span>
                <span class="nav-unified-row-copy"><strong>${_esc(item.title)}</strong><small>${_esc(item.sub || '')}</small></span>
                <span class="nav-unified-row-time"><strong>${fmtSeconds(item.seconds)}</strong><small>${relDate(item.date)}</small></span>
            </div>`).join('');
        const heroCarouselEnabled = tab === 'overview' && overviewHighlights.length > 1;
        const heroPager = heroCarouselEnabled
            ? `<span class="nav-unified-hero-pager" aria-hidden="true"><b class="nav-unified-hero-state${_profileOverviewCarouselPaused ? ' is-paused' : ''}"><svg class="icon-play" viewBox="0 0 12 12"><path d="M2.4 1.4 10 6l-7.6 4.6z"/></svg><svg class="icon-pause" viewBox="0 0 12 12"><path d="M2.2 1.5h2.6v9H2.2zm5 0h2.6v9H7.2z"/></svg></b>${overviewHighlights.map((_, index) => `<i class="${index === _profileOverviewHeroIndex ? 'is-active' : ''}"></i>`).join('')}</span>`
            : '';
        const profileEntryClass = document.documentElement.dataset.profileTransition
            ? ''
            : ` is-entering-${_profileTabTransitionDirection}`;

        body.innerHTML = `
            <div class="nav-unified-profile${entry==='standard'?' profile-standard':''}${profileEntryClass}" style="--profile-accent:${accent}">
                <header class="nav-unified-identity">
                    ${_profileIdentityMarkup()}
                    <button class="nav-unified-edit" id="btnEditProfileHub" tabindex="-1">${_t('navEditProfileBtn','Editar perfil')}</button>
                </header>
                <nav class="nav-unified-tabs" aria-label="${_t('navProfileSections','Seções do perfil')}">${tabs.map(([id,label]) => `<button class="nav-unified-tab${tab === id ? ' is-active' : ''}" data-profile-tab="${id}" tabindex="-1">${label}</button>`).join('')}</nav>
                <div class="nav-unified-main">
                    <section class="nav-unified-hero${hero.isEmpty ? ' is-empty' : ''}${heroCarouselEnabled ? ' is-carousel' : ''}${hero.channelHub ? ' is-twitch-channel' : ''}"${heroCarouselEnabled ? ` id="btnProfileHero" role="button" aria-label="${_esc(_profileOverviewCarouselPaused ? _t('navPlayHighlights','Retomar troca automática') : _t('navPauseHighlights','Pausar troca automática'))}" tabindex="-1"` : ''}>${artImage(hero.artChain?.length ? hero.artChain : [hero.art].filter(Boolean), false, hero.appId ? appName(hero.appId) : _t('navGames','Jogos'), hero.channelHub ? 'is-channel-avatar' : '')}<div class="nav-unified-hero-copy"><span class="nav-unified-kicker">${_esc(hero.kicker)}</span><h3>${_esc(hero.title)}</h3><span class="nav-unified-hero-meta">${_esc(hero.meta)}</span></div>${heroPager}</section>
                    <aside class="nav-unified-recent"${rows.length ? ` id="btnProfileRecent" role="listbox" aria-label="${_esc(sectionTitle)}" tabindex="-1"` : ''}><div class="nav-unified-section-head"><strong>${sectionTitle}</strong></div><div class="nav-unified-list">${rowHtml || `<div class="nav-unified-empty">${tab === 'overview' && trackingEnabled ? _t('navNoActivityToday','Nenhuma atividade hoje.') : trackingEnabled || tab === 'gaming' ? _t('navNoCategoryActivity','Nenhuma atividade nesta categoria ainda.') : _t('navHistoryPausedHint','A coleta está pausada nas configurações do perfil.')}</div>`}</div></aside>
                </div>
                <footer class="nav-unified-stats">${stats.map(([label,value,compact]) => `<div class="nav-unified-stat${compact ? ' is-compact' : ''}"><small>${label}</small><strong>${_esc(value)}</strong></div>`).join('')}</footer>
            </div>`;

        if (tab === 'overview') {
            const time = body.querySelector('.nav-unified-stat strong');
            time.dataset.profileGamingTime = '';
            time.refreshGamingTime = () => {time.textContent = gamingTime();};
        }
        _bindProfileFavorites(body,gameTotals,fmtSeconds);
        applyChannelBackdrop(body.querySelector('.nav-unified-hero'), hero);

        const bindArtFallback = image => {
            let fallbacks = [];
            try { fallbacks = JSON.parse(decodeURIComponent(image.dataset.artFallbacks || '[]')); } catch (_) {}
            image.addEventListener('error', () => {
                const next = fallbacks.shift();
                if (next) image.src = next;
                else image.remove();
            });
        };
        body.querySelectorAll('img[data-art-fallbacks]').forEach(bindArtFallback);

        _contentItems = [...body.querySelectorAll('.nav-unified-tab')];
        const heroButton = body.querySelector('#btnProfileHero');
        const recent = body.querySelector('#btnProfileRecent');
        const edit = body.querySelector('#btnEditProfileHub');
        if (heroButton) _contentItems.push(heroButton);
        if (recent) _contentItems.push(recent);
        if (edit) _contentItems.push(edit);
        if (recent) {
            const recentRows = [...recent.querySelectorAll('.nav-unified-row')];
            const recentList = recent.querySelector('.nav-unified-list');
            let recentIndex = 0;
            const selectRecent = (index, smooth = true) => {
                const next = Math.max(0, Math.min(recentRows.length - 1, index));
                const changed = next !== recentIndex;
                recentIndex = next;
                recentRows.forEach((row, rowIndex) => {
                    const selected = rowIndex === recentIndex;
                    row.classList.toggle('is-current', selected);
                    row.setAttribute('aria-selected', selected ? 'true' : 'false');
                });
                const row = recentRows[recentIndex];
                if (row && recentList) {
                    const rowRect = row.getBoundingClientRect();
                    const listRect = recentList.getBoundingClientRect();
                    if (rowRect.bottom > listRect.bottom)
                        recentList.scrollBy({ top: rowRect.bottom - listRect.bottom, behavior: smooth ? 'smooth' : 'auto' });
                    else if (rowRect.top < listRect.top)
                        recentList.scrollBy({ top: rowRect.top - listRect.top, behavior: smooth ? 'smooth' : 'auto' });
                }
                return changed;
            };
            recent._profileRecentStep = direction => selectRecent(recentIndex + direction);
            recent._profileRecentAtStart = () => recentIndex <= 0;
            recent._profileRecentActive = () => recentRows[recentIndex] || null;
            recentRows.forEach(row => row.addEventListener('contextmenu', event => {
                if (!row.dataset.mediaHistory) return;
                event.preventDefault();
                const rect = row.getBoundingClientRect();
                window._ctxMenuOpen?.(row, rect.right + 2, rect.top);
            }));
        }
        if (heroButton) {
            let requestedHeroIndex = _profileOverviewHeroIndex;
            let highlightRequestToken = 0;
            let cancelActiveTransition = () => {};
            const resolveLoadedArt = sources => new Promise(resolve => {
                const candidates = [...new Set((sources || []).filter(Boolean))];
                const tryCandidate = index => {
                    if (index >= candidates.length) {
                        resolve('');
                        return;
                    }
                    const source = candidates[index];
                    const probe = new Image();
                    let active = true;
                    const timeout = setTimeout(() => {
                        if (!active) return;
                        active = false;
                        tryCandidate(index + 1);
                    }, 4000);
                    probe.onload = async () => {
                        if (!active) return;
                        active = false;
                        clearTimeout(timeout);
                        try { await probe.decode?.(); } catch (_) {}
                        resolve(source);
                    };
                    probe.onerror = () => {
                        if (!active) return;
                        active = false;
                        clearTimeout(timeout);
                        tryCandidate(index + 1);
                    };
                    probe.src = source;
                };
                tryCandidate(0);
            });
            const applyHighlightPresentation = (next, index) => {
                const profile = heroButton.closest('.nav-unified-profile');
                heroButton.classList.toggle('is-empty', !!next.isEmpty);
                heroButton.classList.toggle('is-twitch-channel', !!next.channelHub);
                applyChannelBackdrop(heroButton, next);
                heroButton.querySelector('.nav-unified-kicker').textContent = next.kicker || '';
                heroButton.querySelector('h3').textContent = next.title || '';
                heroButton.querySelector('.nav-unified-hero-meta').textContent = next.meta || '';
                const fallbackLabel = heroButton.querySelector('.nav-unified-art-fallback span');
                if (fallbackLabel) fallbackLabel.textContent = next.appId ? appName(next.appId) : _t('navGames','Jogos');
                profile?.style.setProperty('--profile-accent', accentForHero(next));
                heroButton.querySelectorAll('.nav-unified-hero-pager i').forEach((dot, dotIndex) => {
                    dot.classList.toggle('is-active', dotIndex === index);
                });
            };
            const commitHighlightArt = (loadedSource, durationMs, token, automatic, channelHub = false) => new Promise(resolve => {
                if (!heroButton.isConnected || token !== highlightRequestToken) {
                    resolve(false);
                    return;
                }
                const oldImages = [...heroButton.children].filter(element => element.tagName === 'IMG');
                if (!automatic) {
                    oldImages.forEach(image => image.remove());
                    if (loadedSource) {
                        const image = document.createElement('img');
                        image.src = loadedSource;
                        image.alt = '';
                        if (channelHub) image.classList.add('is-channel-avatar');
                        heroButton.insertBefore(image, heroButton.firstChild);
                    }
                    heroButton.style.setProperty('--hero-fade-duration', '1600ms');
                    resolve(true);
                    return;
                }

                let nextImage = null;
                heroButton.style.setProperty('--hero-fade-duration', `${durationMs}ms`);
                if (loadedSource) {
                    nextImage = document.createElement('img');
                    nextImage.src = loadedSource;
                    nextImage.alt = '';
                    nextImage.className = `is-next-art${channelHub ? ' is-channel-avatar' : ''}`;
                    heroButton.insertBefore(nextImage, heroButton.firstChild);
                }

                let cleaned = false;
                const finish = () => {
                    if (cleaned) return;
                    cleaned = true;
                    oldImages.forEach(image => image.remove());
                    nextImage?.classList.remove('is-next-art', 'is-visible');
                    if (cancelActiveTransition === cancel) cancelActiveTransition = () => {};
                    resolve(token === highlightRequestToken);
                };
                const cancel = () => {
                    if (cleaned) return;
                    cleaned = true;
                    nextImage?.remove();
                    oldImages.forEach(image => {
                        image.style.transition = 'none';
                        image.classList.remove('is-leaving-art');
                        requestAnimationFrame(() => image.style.removeProperty('transition'));
                    });
                    if (cancelActiveTransition === cancel) cancelActiveTransition = () => {};
                    resolve(false);
                };
                cancelActiveTransition = cancel;
                requestAnimationFrame(() => requestAnimationFrame(() => {
                    if (token !== highlightRequestToken) {
                        cancel();
                        return;
                    }
                    oldImages.forEach(image => image.classList.add('is-leaving-art'));
                    nextImage?.classList.add('is-visible');
                    if (durationMs === 0) finish();
                }));
                nextImage?.addEventListener('transitionend', event => {
                    if (event.propertyName === 'opacity') {
                        if (token === highlightRequestToken) finish();
                        else cancel();
                    }
                }, { once:true });
                setTimeout(() => token === highlightRequestToken ? finish() : cancel(), durationMs + 280);
            });
            const applyHighlight = (step, automatic = false) => {
                _clearProfileOverviewCarousel();
                if (!automatic) cancelActiveTransition();
                requestedHeroIndex = (requestedHeroIndex + step + overviewHighlights.length) % overviewHighlights.length;
                _profileOverviewHeroIndex = requestedHeroIndex;
                const next = overviewHighlights[requestedHeroIndex];
                applyHighlightPresentation(next, requestedHeroIndex);
                const chain = next.artChain?.length ? next.artChain : [next.art].filter(Boolean);
                const token = ++highlightRequestToken;
                resolveLoadedArt(chain).then(async loadedSource => {
                    if (token !== highlightRequestToken || !heroButton.isConnected) return;
                    const reduceMotion = window.matchMedia?.('(prefers-reduced-motion: reduce)')?.matches;
                    const completed = await commitHighlightArt(loadedSource, reduceMotion ? 0 : 1600, token, automatic, !!next.channelHub);
                    if (completed && token === highlightRequestToken && heroButton.isConnected)
                        _scheduleProfileOverviewCarousel(overviewHighlights.length);
                });

                if (_profileOverviewCarouselPaused && !automatic) {
                    _profileOverviewStoredKind = next.kind || '';
                    _persistProfileOverviewCarousel(_profileOverviewStoredKind);
                }
            };
            const toggleCarousel = () => {
                _profileOverviewCarouselPaused = !_profileOverviewCarouselPaused;
                const current = overviewHighlights[requestedHeroIndex];
                if (_profileOverviewCarouselPaused) _profileOverviewStoredKind = current?.kind || '';
                _persistProfileOverviewCarousel(_profileOverviewStoredKind);
                heroButton.querySelector('.nav-unified-hero-state')?.classList.toggle('is-paused', _profileOverviewCarouselPaused);
                heroButton.setAttribute('aria-label', _profileOverviewCarouselPaused
                    ? _t('navPlayHighlights','Retomar troca automática')
                    : _t('navPauseHighlights','Pausar troca automática'));
                _scheduleProfileOverviewCarousel(overviewHighlights.length);
            };
            heroButton._profileHeroStep = applyHighlight;
            heroButton.addEventListener('click', toggleCarousel);
            _profileOverviewAdvance = applyHighlight;
        } else {
            _profileOverviewAdvance = null;
        }
        body.querySelectorAll('.nav-unified-tab').forEach(button => button.addEventListener('click', () => {
            if (button.dataset.profileTab === tab) return;
            _profileCardReturn = null;
            const currentTabIndex = tabs.findIndex(([id]) => id === tab);
            const nextTabIndex = tabs.findIndex(([id]) => id === button.dataset.profileTab);
            const direction = nextTabIndex < currentTabIndex ? 'back' : 'forward';
            _profileSubView = button.dataset.profileTab === 'overview' ? null : button.dataset.profileTab;
            _contentIdx = nextTabIndex;
            _renderProfileWithTransition(direction, nextTabIndex);
        }));
        edit?.addEventListener('click', _openProfileEditor);
        if (tab === 'overview') {
            overviewHighlights.forEach((item, index) => {
                if (index === _profileOverviewHeroIndex) return;
                const source = item.artChain?.[0] || item.art;
                if (source) {
                    const preload = new Image();
                    preload.src = source;
                }
            });
        }
        _scheduleProfileOverviewCarousel(tab === 'overview' ? overviewHighlights.length : 0);
    }

