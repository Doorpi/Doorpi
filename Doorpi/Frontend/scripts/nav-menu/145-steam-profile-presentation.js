    // Steam presentation owns only transient view data. Persistence stays in the host.
    let _steamProfileView = { profileId:'', requested:false, games:[] };
    let _steamAchievementRequest = 0;
    let _steamAchievementGame = 0;
    let _steamAchievementOffset = 0;
    let _steamAchievementDetail = null;
    // Resolve only visible images that failed. Share each public store lookup across cards.
    const steamHeaderCache = new Map();
    function acceptSteamHeader(data) {
        steamHeaderCache.set(data.appId, { image: data.image, at: Date.now() });
        if (!data.image) return;
        document.querySelectorAll('img[data-steam-header]').forEach(img => {
            if (Number(img.dataset.steamHeader) === data.appId && img.src !== data.image) img.src = data.image;
        });
    }
    document.addEventListener('error', event => {
        const img = event.target;
        if (!(img instanceof HTMLImageElement)) return;
        if (img.closest('[data-retro-game] .nav-profile-game-art')) {
            img.remove();
            return;
        }
        if (img.closest('.nav-trophy-art')) {
            const url = new URL(img.src);
            if (url.hostname === 'cdn.cloudflare.steamstatic.com') {
                url.hostname = 'cdn.fastly.steamstatic.com';
                img.src = url.href;
            } else {
                img.remove();
            }
            return;
        }
        const match = /^https:\/\/cdn\.cloudflare\.steamstatic\.com\/steam\/apps\/(\d+)\/header\.jpg$/.exec(img.src);
        if (img.dataset.steamHeader) return;
        const id = Number(match?.[1] || img.closest('[data-steam-game]')?.dataset.steamGame);
        if (!Number.isSafeInteger(id) || id <= 0) return;
        img.dataset.steamHeader = String(id);
        const cached = steamHeaderCache.get(id);
        if (cached?.image && cached.image !== img.src) img.src = cached.image;
        else if (!cached || Date.now() - cached.at > 300000) {
            steamHeaderCache.set(id, { at: Date.now() });
            postToHost?.({ action: 'steamGameHeader', appId: id });
        }
    }, true);
    function _steamView(requestStatus = true) {
        const profileId = String(window._doorpiCurrentUserId || _menuData.user?.Id || '');
        if (_steamProfileView.profileId !== profileId) {
            _steamProfileView = { profileId, requested:false, games:[] };
            _steamAchievementGame = 0; _steamAchievementOffset = 0; _steamAchievementDetail = null;
            ++_steamAchievementRequest;
        }
        if (requestStatus && profileId && !_steamProfileView.requested) {
            _steamProfileView.requested = true;
            postToHost?.({ action:'steamProfileStatus', profileId, profileArtwork:true });
        }
        return _steamProfileView;
    }
    const _steamMedalNames = () => Object.fromEntries(['gold','silver','bronze','iron'].map(key=>[key,_t('steam.'+key)]));
    function _setProfileArtwork(part,value,metadata={}) {
        const user = _menuData.user;
        if (!user.Id || user.Id !== window._doorpiCurrentUserId) return;
        if (part === 'avatarGame' && value && !/^https:\/\/[^"<>\s]+$/i.test(value)) value = '';
        if (part === 'avatarGame' && user.AvatarFromGame && user.GameAvatarUrl === value) return;
        const patch = part === 'cover' ? {
            CoverBase64:value, CoverSource:metadata.source || '', CoverSourceUrl:metadata.sourceUrl || '',
            CoverSteamGridAssetId:Number(metadata.steamGridAssetId || 0),
            CoverUsesMostPlayedGame:!!metadata.useMostPlayedGame
        } : {AvatarFromGame:true,GameAvatarUrl:value};
        Object.assign(user,patch);
        if (window._doorpiProfile?.Id === user.Id) Object.assign(window._doorpiProfile,patch);
        postToHost({action:'setProfileArtwork',userId:user.Id,part,value,...(part==='cover'?{
            source:patch.CoverSource, sourceUrl:patch.CoverSourceUrl, steamGridAssetId:patch.CoverSteamGridAssetId,
            useMostPlayedGame:patch.CoverUsesMostPlayedGame
        }:{})});
        if (part === 'avatarGame') window._applyDoorpiTopProfile?.(user);
    }
    function _profileIdentityMarkup() {
        const user = _menuData.user || {};
        const photo = user.AvatarFromGame && user.GameAvatarUrl || user.PhotoBase64;
        const image = window._doorpiProfilePhotoMarkup?.(user) ||
            (photo ? '<img alt="" src="'+_esc(window._doorpiUserPhotoSrc?.(photo) || 'data:image/png;base64,'+photo)+'">' : '');
        return `<div class="nav-unified-avatar">${image || '◎'}</div>
            <div class="nav-unified-name"><h2>${_esc(user.Name || 'Doorpi')}</h2></div>
            <dl class="nav-profile-record"></dl>
            <section class="nav-profile-favorites"><h3>${_esc(_t('navMostPlayedGames'))}</h3><ol></ol></section>`;
    }
    function _bindProfileFavorites(body, library, fmtSeconds, onRanked) {
        const list = body.querySelector('.nav-profile-favorites ol');
        list.refreshFavorites = () => {
            const state = _steamView();
            const ranked = _profileGameRows(library,{...state,gameOrder:'hours'});
            onRanked?.(ranked,state);
            const record = body.querySelector('.nav-profile-record');
            const minutes = ranked.reduce((sum,game)=>sum+game.minutes,0);
            const librarySize = _menuData.gamesTotal ?? _menuData.games?.length ?? 0;
            const [label,value] = minutes > 0 ? ['navGamingTime',fmtSeconds(minutes*60)] : ['navProfileLibrarySize',librarySize.toLocaleString()];
            record.innerHTML = `<div><dt>${_esc(_t(label))}</dt><dd>${_esc(value)}</dd></div>`;
            const games = ranked.filter(game=>game.minutes>0).slice(0,3);
            const user = _menuData.user;
            const gameArt = games.length ? _profileGameArt(games[0]) : '';
            if (user.AvatarFromGame && gameArt && gameArt !== user.GameAvatarUrl) {
                _setProfileArtwork('avatarGame',gameArt);
                const avatar = body.querySelector('.nav-unified-avatar');
                const img = document.createElement('img');
                img.src = gameArt;
                img.alt = '';
                avatar?.replaceChildren(img);
            }
            list.parentElement.querySelector('.nav-profile-cover')?.remove();
            if (user.CoverBase64 || user.CoverSourceUrl) {
                const cover = document.createElement('img');
                cover.alt = '';
                cover.className = 'nav-profile-cover';
                cover.src = user.CoverBase64 ? 'data:image/jpeg;base64,' + user.CoverBase64 : user.CoverSourceUrl;
                list.before(cover);
            }
            list.replaceChildren(...games.map((game,index)=>{
                const item = document.createElement('li');
                const title = document.createElement('strong');
                const time = document.createElement('small');
                title.textContent = game.name;
                time.textContent = fmtSeconds(game.minutes*60);
                const art = _profileGameArt(game);
                if (art) {
                    const img = document.createElement('img');
                    img.alt = '';
                    img.loading = 'lazy';
                    img.decoding = 'async';
                    img.onerror = () => { if (!img.dataset.steamHeader) img.remove(); };
                    img.src = art;
                    item.append(img);
                    if (index===0 && !user.CoverBase64 && !user.CoverSourceUrl) {
                        const cover = img.cloneNode();
                        cover.src = _profileBanner(game);
                        cover.className = 'nav-profile-cover';
                        cover.onerror = () => {
                            cover.onerror = () => cover.remove();
                            cover.src = art;
                        };
                        list.before(cover);
                    }
                }
                item.append(title,time);
                return item;
            }));
        };
        list.refreshFavorites();
    }
    function _steamSummaryMarkup(showPlatinum=true) {
        const state = _steamView();
        const value = count => count == null ? '—' : Math.max(0,Number(count)||0).toLocaleString();
        return `<div class="nav-achievement-summary" title="${_t('steam.medalsNote')}" aria-label="${_t('steam.achievements')}">
            ${showPlatinum?`<span class="nav-medal nav-medal-platinum" title="${_t('steam.platinumTitle')}">${_trophySvg('platinum')}<strong>${value((state.completedGames ?? 0)+(state.retroCompleted || 0))}</strong><small>${_t('steam.platinum')}</small></span>`:''}
            ${Object.entries(_steamMedalNames()).map(([key,name])=>`<span class="nav-medal nav-medal-${key}" title="${name}"><i>${_trophySvg(key)}</i><strong>${value(state.medals?.[key])}</strong><small>${name}</small></span>`).join('')}</div>`;
    }

    function _steamTier(percent) {
        if (percent == null || !Number.isFinite(Number(percent)) || percent < 0 || percent > 100) return 'unknown';
        return percent<=7?'gold':percent<=20?'silver':percent<=50?'bronze':'iron';
    }
    function _steamMedal(percent) {
        const key = _steamTier(percent);
        if (key === 'unknown') return _t('steam.medalUnknown');
        return _steamMedalNames()[key]+' · '+Number(percent).toLocaleString(undefined,{maximumFractionDigits:2})+_t('steam.players');
    }
    function _acceptRetroTrophyItems(data) {
        const appId = 'retro:'+data.gameId;
        if (appId!==_steamAchievementGame || data.profileId!==_steamView(false).profileId ||
            data.requestId!==String(_steamAchievementRequest)) return;
        const all = data.items || [];
        const previous = _steamAchievementDetail?.items || [];
        const focused = document.activeElement?.dataset.retroTrophy;
        const index = focused ? all.findIndex(item=>String(item.ApiName)===focused) : -1;
        const limit = Math.max(40,previous.length,index+1);
        _acceptSteamPresentation({...data, type:'steamProfileAchievements', appId,
            error:data.items ? '' : _t('steam.loadError'), total:all.length, restoreIndex:index,
            items:all.slice(0,limit), remaining:all.slice(limit)});
    }
    function _requestSteamAchievements(appId, offset = 0, refresh = false) {
        _steamAchievementGame = appId;
        _steamAchievementOffset = offset;
        if (!offset && !refresh) _steamAchievementDetail = null;
        const pendingId = ++_steamAchievementRequest;
        if (offset && _steamAchievementDetail?.remaining) {
            const detail = _steamAchievementDetail;
            detail.pending = true;
            const items = detail.remaining.splice(0,40);
            _acceptSteamPresentation({type:'steamProfileAchievements',profileId:_steamView().profileId,requestId:String(pendingId),appId,items,total:detail.total});
            return;
        }
        if (_steamAchievementDetail) _steamAchievementDetail.pending = true;
        const request = _steamAchievementRequest, profile = _steamView().profileId;
        if (typeof appId === 'string') {
            postToHost?.({action:'retroTrophyItems', profileId:profile,
                gameId:Number(appId.slice('retro:'.length)), requestId:String(pendingId)});
        } else postToHost?.({ action:'steamProfileAchievements', appId, offset, requestId:String(pendingId) });
        setTimeout(()=>{
            if(request!==_steamAchievementRequest || profile!==_steamView().profileId || (_steamAchievementDetail && !_steamAchievementDetail.pending)) return;
            _acceptSteamPresentation({type:'steamProfileAchievements',profileId:profile,requestId:String(request),appId,items:[],error:_t('steam.loadError')});
        },8000);
    }
    function _acceptSteamPresentation(data) {
        const state = _steamView(false);
        if (!state.profileId || String(data.profileId) !== state.profileId) return;
        if (!state.gameOrder && ['earned','hours','recent'].includes(data.gameOrder)) state.gameOrder=data.gameOrder;
        if (data.type === 'steamProfileStatus' && data.silent) {
            if (!Array.isArray(data.achievementIndex)) return;

            state.games = data.achievementIndex;
            const retroChanged = Array.isArray(data.retroIndex) &&
                JSON.stringify(state.retroIndex || []) !== JSON.stringify(data.retroIndex);
            if (retroChanged) {
                state.retroIndex = data.retroIndex;
                state.retroEarned = data.retroIndex.reduce((sum,game)=>sum+game.unlocked,0);
                state.retroCompleted = data.retroIndex.filter(game=>game.total>0 && game.total===game.unlocked).length;
            }
            for (const key of ['achievementCount','completedGames','achievementGames','medals','gameCount'])
                state[key] = data[key];
            const view = document.querySelector('.nav-achievements-profile');
            view?.refreshTrophies?.(data,retroChanged);
            document.querySelector('.nav-profile-favorites ol')?.refreshFavorites?.();
            document.querySelector('[data-profile-gaming-time]')?.refreshGamingTime?.();
            for (const [tier,count] of Object.entries({...state.medals,platinum:(state.completedGames || 0)+(state.retroCompleted || 0)})) {
                for (const value of document.querySelectorAll('.nav-achievement-summary .nav-medal-'+tier+' strong')) {
                    const text = Number(count || 0).toLocaleString();
                    if (value.textContent!==text) value.textContent=text;
                }
            }
            return;
        }
        if (data.type === 'steamProfileStatus') {
            const summaryChanged = ['achievementCount','completedGames','achievementGames','gameCount'].some(key => data[key] != null && data[key] !== state[key]);
            for (const key of ['linked','steamId','displayName','gameCount','achievementCount','completedGames','achievementGames','medals','busy','message','phase','progressCurrent','progressTotal','progressPercent','firstSync','pending'])
                if (data[key] != null) state[key] = data[key];
            window._refreshSteamProfileSyncUi?.();
            if (Array.isArray(data.achievementIndex)) {
                _acceptSteamPresentation({...data,silent:true});
            } else if (summaryChanged) {
                document.querySelector('.nav-profile-favorites ol')?.refreshFavorites?.();
            }
            return;
        } else {
            if (data.requestId !== String(_steamAchievementRequest) || data.appId !== _steamAchievementGame) return;
            if (_steamAchievementOffset && _steamAchievementDetail) {
                if (!_steamAchievementDetail.pending) return;
                _steamAchievementDetail.pending = false;
                _steamAchievementDetail.items.push(...(data.items || []));
                _steamAchievementDetail.error = data.error;
                if (data.total != null) _steamAchievementDetail.total = data.total;
                const list = document.querySelector('.nav-achievement-detail-list');
                if (list && data.items?.length && !data.error) {
                    const cards = data.items.map((item,index) => _steamTrophyCard(item,_steamAchievementOffset+index)).join('');
                    list.insertAdjacentHTML('beforeend',cards);
                    for (const card of Array.from(list.children).slice(-data.items.length)) {
                        _bindSteamFocus(card,_contentItems.length);
                        _contentItems.push(card);
                    }
                    return;
                }
                if (!data.items?.length && !data.error) _steamAchievementDetail.total = _steamAchievementDetail.items.length;
            } else _steamAchievementDetail = data;
        }
        if (window.isNavMenuOpen && CATS[_catIdx]?.id === 'profile' && _profileSubView === 'gaming') {
            const sortDialog = document.querySelector('.nav-profile-sort-dialog[open]');
            if (sortDialog) {
                sortDialog.dataset.refreshOnClose = 'true';
                return;
            }
            const active = document.activeElement;
            const enterTrophies = active?.dataset.enterTrophies === data.requestId && data.type === 'steamProfileAchievements' && data.items?.length;
            const focusKey = enterTrophies ? 'trophy-0' : data.restoreIndex>=0 ? 'trophy-'+data.restoreIndex : active?.dataset.steamFocus;
            const gameScroll = document.querySelector('.nav-achievement-game-list')?.scrollTop || 0;
            const detailScroll = document.querySelector('.nav-achievement-detail-list')?.scrollTop || 0;
            _renderContent('profile');
            const games = document.querySelector('.nav-achievement-game-list'), details = document.querySelector('.nav-achievement-detail-list');
            if(games) games.scrollTop = gameScroll;
            if(details) details.scrollTop = detailScroll;
            if (!_topbarFocus) {
                const index = _contentItems.findIndex(item => item.dataset.steamFocus === focusKey);
                if (index >= 0) _contentIdx = index;
                _contentIdx = Math.max(0,Math.min(_contentIdx,_contentItems.length-1));
                _updateContentFocus();
                if (data.restoreIndex>=0 && details) _revealInsideScrollContainer(_contentItems[_contentIdx],details,12,true);
            }
        }
    }
    function trophyImage(item, appId) {
        if (item.IconUrl) {
            try {
                const url = new URL(item.IconUrl);
                if (url.protocol === 'https:' && (url.hostname.endsWith('.steamstatic.com') || ['media.steampowered.com','steamcdn-a.akamaihd.net'].includes(url.hostname))) return url.href;
            } catch {}
        }
        return /^[a-f0-9]{40}\.(jpg|png)$/i.test(item.IconFile || '')
            ? 'https://cdn.cloudflare.steamstatic.com/steamcommunity/public/images/apps/'+Number(appId)+'/'+item.IconFile : '';
    }
    function _steamTrophyCard(item,index) {
        const retro = typeof _steamAchievementGame === 'string';
        const tier = _steamTier(item.GlobalUnlockPercent);
        const src = !retro && trophyImage(item, _steamAchievementGame);
        const art = src ? '<img loading="'+(index < 6 ? 'eager' : 'lazy')+'" decoding="async" alt="" src="'+_esc(src)+'">' : '';
        const date = item.Unlocked && item.UnlockTimeUnix > 0 ? ' · '+new Date(item.UnlockTimeUnix*1000).toLocaleDateString() : '';
        const population = retro && Number.isInteger(item.NumDistinctPlayers) && item.NumDistinctPlayers > 0 &&
            Number.isInteger(item.NumAwarded) && item.NumAwarded >= 0 && item.NumAwarded <= item.NumDistinctPlayers
            ? item.NumAwarded.toLocaleString() + '/' + item.NumDistinctPlayers.toLocaleString() : '';
        const points = retro && Number.isInteger(item.RetroPoints) && item.RetroPoints > 0
            ? item.RetroPoints.toLocaleString() + ' RetroPoints' : '';
        const context = [population,points].filter(Boolean).join(' · ');
        const caption = _steamMedal(item.GlobalUnlockPercent) + (context ? '<br>' + context : '');
        return `<article class="nav-achievement-item nav-medal-${tier}${item.Unlocked?' is-unlocked':''}" tabindex="-1" data-steam-focus="trophy-${index}" ${retro ? 'data-retro-trophy="'+Number(item.ApiName)+'"' : ''}>
            <span class="nav-trophy-art">${_trophySvg(tier)}${art}</span>
            <small>${caption}</small><h4>${_esc(item.Name)}</h4>
            ${item.Description ? '<p>'+_esc(item.Description)+'</p>' : ''}
            <small>${_t(item.Unlocked?'steam.unlocked':'steam.locked')}${item.Hardcore ? ' · Hardcore' : ''}${date}</small></article>`;
    }
    function _loadMoreTrophies() {
        const detail = _steamAchievementDetail;
        if (detail && !detail.pending && !detail.error && detail.items.length < detail.total)
            _requestSteamAchievements(_steamAchievementGame,detail.items.length);
    }
    function _bindSteamFocus(item) {
        // A stationary pointer may enter a different card when the controller scrolls the list.
        item.addEventListener('pointermove',event => {
            if ((!event.movementX && !event.movementY) || document.activeElement===item) return;
            const index = _contentItems.indexOf(item);
            if (index < 0) return;
            _contentIdx=index;
            _setTopbarFocus(false);
        });
    }
    function _profileGameRows(library,state) {
        const rows = new Map();
        for (const game of state.games) {
            const key = 'steam:'+game.AppId;
            const previous = rows.get(key);
            rows.set(key,{key, name:game.Name, minutes:Math.max(previous?.minutes || 0,game.PlaytimeMinutes || 0),
                lastPlayed:Math.max(previous?.lastPlayed || 0,(game.LastPlayedUnix || 0)*1000), steam:game});
        }
        for (const [key,item] of library) {
            if (/^Steam \d+$/.test(item.Name || '') && !rows.has(key)) continue;
            const row = rows.get(key) || {key,name:item.Name};
            row.minutes = Math.max(row.minutes || 0,Number(item.TotalPlaytimeMinutes) || 0);
            row.lastPlayed = Math.max(row.lastPlayed || 0,Date.parse(item.LastPlayed) || 0);
            row.banner = item.ProfileBannerLocalImage || item.ProfileBannerImageUrl;
            row.art = item.GridHorizontalStaticImage || item.HistoryHorizontalLocalImage || item.GridHorizontalImage || item.HistoryHorizontalImageUrl || item.GridStaticImage || item.GridImage;
            const historyMatch = item.profileHistory;
            if (historyMatch) {
                row.historyId = historyMatch.Id || '';
                row.historyName = historyMatch.Name;
            }
            rows.set(key,row);
        }
        // A RetroAchievements game can have the same numeric ID or title as an unrelated Steam edition.
        for (const retro of state.retroIndex || []) {
            const key = 'retro:'+retro.id;
            const art = /^https:\/\//i.test(retro.art || '') ? retro.art : '';
            rows.set(key,{key,retro,art,name:retro.name,minutes:0,lastPlayed:0});
        }
        const score = row => {
            if (state.gameOrder === 'recent') return row.lastPlayed;
            if (state.gameOrder === 'hours') return row.minutes;
            return row.retro?.unlocked || row.steam?.unlocked || 0;
        };
        return [...rows.values()].sort((a,b) => score(b)-score(a) || b.minutes-a.minutes || a.name.localeCompare(b.name));
    }
    function _gameProgress(row) {
        const game = row.retro || row.steam;
        if (!game?.total) return _t('steam.noTrophies');
        return _t('steam.progress','',game.unlocked,game.total)+' · '+_t('steam.remaining','',game.total-game.unlocked);
    }
    function _retroSource(game) {
        const mastery = game.total>0 && game.hardcore===game.total;
        return 'RetroAchievements · '+_esc(game.system || '')+(mastery ? ' · '+_t('steam.retroMastery') : '');
    }
    function _gameTiers(game) {
        if (!game?.total) return '';
        const tiers = Object.entries(_steamMedalNames());
        if (game.total === game.unlocked) tiers.unshift(['platinum',_t('steam.platinum')]);
        return tiers.map(([tier,label]) => `<span class="nav-game-tier nav-medal-${tier}" title="${label}" aria-label="${label} · ${tier==='platinum'?1:game.medals?.[tier]??'—'}">${_trophySvg(tier)}<b>${tier==='platinum'?1:game.medals?.[tier]??'—'}</b></span>`).join('');
    }
    function _profileBanner(row) {
        return row?.banner || (row?.steam ? 'https://cdn.cloudflare.steamstatic.com/steam/apps/'+Number(row.steam.AppId)+'/library_hero.jpg' : row && _profileGameArt(row));
    }
    function _profileGameArt(row) {
        return row.art || (row.steam ? 'https://cdn.cloudflare.steamstatic.com/steam/apps/'+Number(row.steam.AppId)+'/header.jpg' : '');
    }
    function _profileGameRow(row,index,fmtSeconds) {
        const game = row.retro || row.steam;
        const art = _profileGameArt(row);
        const source = row.retro ? _retroSource(row.retro) : row.minutes?fmtSeconds(row.minutes*60):_t('steam.zeroHours');
        const retroArt = '<svg viewBox="0 0 88 48" fill="currentColor" aria-hidden="true"><path fill-rule="evenodd" d="M8 2H80V6H84V42H80V46H8V42H4V6H8ZM10 8V40H78V8Z M20 14H28V20H34V28H28V34H20V28H14V20H20Z M53 24H61V32H53Z M64 16H72V24H64Z"/></svg>';
        return `<button class="nav-achievement-game" data-game-row="${index}" ${row.retro ? 'data-retro-game="'+game.id+'"' : game?'data-steam-game="'+Number(game.AppId)+'"':''} ${row.historyName?`data-history-game-name="${_esc(row.historyName)}" data-history-game-id="${_esc(row.historyId || '')}"`:''} data-steam-focus="${_esc(row.key)}" tabindex="-1">
            <span class="nav-profile-game-art" aria-hidden="true">${row.retro ? retroArt : '<i>'+_esc(row.name.trim().slice(0,2).toLocaleUpperCase())+'</i>'}${art?'<img loading="lazy" alt="" src="'+_esc(art)+'">':''}</span>
            <span class="nav-profile-game-title"><strong>${_esc(row.name)}</strong><small>${source}</small></span>
            <span class="nav-game-progress" aria-label="${_gameProgress(row)}" title="${_gameProgress(row)}">${game?.total?`<b>${Math.floor(game.unlocked/game.total*100)}%</b><progress aria-hidden="true" max="${game.total}" value="${game.unlocked}"></progress>`:'—'}</span>
            <span class="nav-game-tier-list">${_gameTiers(game)}</span></button>`;
    }
    function _renderProfileGames(body,library,fmtSeconds,entry) {
        const gamesFirst = entry === 'games';
        const compact = gamesFirst || entry === 'cards' || entry === 'standard';
        const state = _steamView();
        const rows = _profileGameRows(library,state);
        const selected = rows.find(row=>row.key===state.openGame);
        const tabs = [...(gamesFirst?[]:[['overview','navProfileOverview']]),['gaming','navGames'],['film-series','navFilmsSeries'],['streaming','navStreamingVideos'],['music','navMusic'],['catalog','navIgdbLinks']];
        const selectedGame = selected?.retro || selected?.steam;
        const selectedId = selected?.retro ? selected.key : selected?.steam?.AppId;
        if (selectedGame?.total && _steamAchievementGame !== selectedId)
            _requestSteamAchievements(selectedId);
        const detail = selectedGame ? _steamAchievementDetail : null;
        const items = detail?.items || [];
        const orders = [['earned','steam.achievements'],['recent','steam.recentOrder'],['hours','steam.hoursOrder']];
        const sortOptions = `<div class="nav-game-sort" role="group" aria-label="${_t('steam.sortBy')}">
            ${orders.map(([key,label])=>`<button type="button" tabindex="-1" data-game-order="${key}" ${compact?'':'data-steam-focus="order-'+key+'"'} aria-pressed="${(state.gameOrder || 'earned')===key}">${_t(label)}</button>`).join('')}</div>`;
        const sortBar = compact ? `<button class="nav-profile-sort-trigger" type="button" tabindex="-1" aria-haspopup="dialog"><kbd>Y</kbd> ${_esc(_t('steam.sortBy'))}</button>
            <dialog class="nav-profile-sort-dialog" aria-label="${_esc(_t('steam.sortBy'))}"><h3>${_esc(_t('steam.sortBy'))}</h3>${sortOptions}</dialog>` : sortOptions;
        const back = '<button class="nav-back-btn" data-steam-focus="back" tabindex="-1">‹ '+_t('navGames')+'</button>';
        const content = selected ? `<section class="nav-achievement-details">
            <header>${back}<div><h3>${_esc(selected.name)}</h3><p>${selected.retro ? _retroSource(selected.retro)+' · '+_t('steam.retroBase')+' · ' : ''}${_gameProgress(selected)}${selected.retro ? ' · '+selected.retro.hardcore+' Hardcore' : selected.steam?.total?' · '+_t(selected.steam.unlocked ? 'steam.earnedByRarity' : 'steam.rarestFirst'):''}</p></div><span class="nav-game-tier-list">${_gameTiers(selectedGame)}</span></header>
            <div class="nav-achievement-detail-list nav-profile-grid" aria-label="${_t('steam.list')}">
            ${items.map(_steamTrophyCard).join('') || '<p class="nav-achievement-empty" role="status">'+_esc(detail?.error || (selectedGame?.total && !detail?_t('steam.loading'):_t('steam.noTrophies')))+'</p>'}</div>
            ${items.length && detail.error?'<p role="status">'+_esc(detail.error)+'</p>':''}</section>`
            : `<section class="nav-achievement-games"><header><div class="nav-steam-games-heading"><div><h3>${_t('steam.yourGames')}</h3><small id="navSteamGamesStatus" role="status" aria-live="polite"></small></div>${state.linked || state.retroIndex?.length?'':'<button data-steam-focus="connect" class="nav-icon-btn" tabindex="-1">'+_t('steam.connect')+'</button>'}</div>${compact?'':_steamSummaryMarkup()}${sortBar}</header>
            <div class="nav-steam-games-progress" id="navSteamGamesProgress" hidden><progress id="navSteamGamesProgressBar" max="100" value="0" aria-label="${_esc(_t('steam.syncProgress'))}"></progress><small id="navSteamGamesProgressHint"></small><span id="navSteamGamesFirstSyncHint" hidden>${_esc(_t('steam.firstSyncHint'))}</span></div>
            <div class="nav-achievement-game-list nav-profile-grid">${rows.map((row,i)=>_profileGameRow(row,i,fmtSeconds)).join('') || '<p class="nav-achievement-empty">'+_t('navGameHistoryEmpty')+'</p>'}</div></section>`;
        body.innerHTML = `<div class="nav-unified-profile nav-achievements-profile${entry==='standard'?' profile-standard':''}">
            <header class="nav-unified-identity">${_profileIdentityMarkup()}${compact?'<button class="nav-unified-edit" data-steam-focus="edit" tabindex="-1">'+_esc(_t('navEditProfileBtn'))+'</button>':''}</header>
            <nav class="nav-unified-tabs" aria-label="${_t('navProfileSections')}">${tabs.map(([id,label])=>`<button class="nav-unified-tab${id==='gaming'?' is-active':''}" data-profile-tab="${id}" data-steam-focus="tab-${id}" tabindex="-1">${_t(label)}</button>`).join('')}</nav>
            ${content}</div>`;
        _bindProfileFavorites(body,library,fmtSeconds);
        _contentItems = [...body.querySelectorAll('[data-steam-focus]:not([data-steam-focus=edit])')];
        const editButton = body.querySelector('[data-steam-focus=edit]');
        if (editButton) _contentItems.push(editButton);
        _contentItems.forEach(_bindSteamFocus);
        window._refreshSteamProfileSyncUi = () => {
            const activeState = _steamView();
            const status = document.querySelector('#navSteamGamesStatus');
            const isRunning = activeState.busy && activeState.phase !== 'authorizing';
            if (status) status.textContent = activeState.phase === 'authorizing' ? _t('steam.waiting') :
                isRunning ? _t('steam.syncing') : activeState.pending ? _t('steam.partialShort') : '';
            const progress = document.querySelector('#navSteamGamesProgress');
            const bar = document.querySelector('#navSteamGamesProgressBar');
            const hint = document.querySelector('#navSteamGamesProgressHint');
            const firstHint = document.querySelector('#navSteamGamesFirstSyncHint');
            if (progress) progress.hidden = !isRunning;
            if (bar) {
                bar.value = Math.max(0, Math.min(99, Number(activeState.progressPercent) || 0));
                bar.classList.toggle('is-pending', !isRunning && !!activeState.pending);
            }
            if (hint) hint.textContent = activeState.progressTotal > 0
                ? `${activeState.progressCurrent || 0} / ${activeState.progressTotal} · ${activeState.message || ''}`
                : activeState.message || '';
            if (firstHint) {
                firstHint.hidden = !activeState.firstSync || (!isRunning && !activeState.pending);
                firstHint.textContent = activeState.pending && !isRunning ? _t('steam.resumeHint') : _t('steam.firstSyncHint');
            }
        };
        window._refreshSteamProfileSyncUi();
        editButton?.addEventListener('click',_openProfileEditor);
        const dialog = body.querySelector('.nav-profile-sort-dialog');
        const trigger = body.querySelector('.nav-profile-sort-trigger');
        if (trigger) trigger.onclick = () => {
            if (dialog.open) return;
            dialog.showModal();
            const place = () => {
                const anchor = trigger.getBoundingClientRect();
                const gap = 8;
                const below = anchor.bottom + gap;
                const top = below + dialog.offsetHeight <= innerHeight - gap ? below : anchor.top - dialog.offsetHeight - gap;
                dialog.style.top = Math.max(gap, top) + 'px';
                dialog.style.left = Math.max(gap, Math.min(anchor.right - dialog.offsetWidth, innerWidth - dialog.offsetWidth - gap)) + 'px';
            };
            place();
            const tracking = new AbortController();
            window.addEventListener('resize', place, {signal:tracking.signal});
            dialog.addEventListener('close', () => tracking.abort(), {once:true});
            dialog.querySelector('[aria-pressed=true]').focus();
        };
        const focus = key => {
            _contentIdx = Math.max(0,_contentItems.findIndex(item=>item.dataset.steamFocus===key));
            _setTopbarFocus(false);
        };
        dialog?.addEventListener('close',()=>{
            if (!dialog.isConnected || !dialog.dataset.refreshOnClose) return;
            const key = _contentItems[_contentIdx]?.dataset.steamFocus;
            state.gameScroll = body.querySelector('.nav-achievement-game-list')?.scrollTop || 0;
            _renderContent('profile');
            if (!_topbarFocus) focus(key);
        });
        const closeDetail = () => {
            state.openGame = null;
            _steamAchievementGame = 0; _steamAchievementDetail = null; ++_steamAchievementRequest;
        };
        body.querySelectorAll('[data-profile-tab]').forEach(button=>button.onclick=()=>{
            _profileCardReturn = null;
            closeDetail();
            _profileSubView = button.dataset.profileTab==='overview'?null:button.dataset.profileTab;
            _contentIdx = Math.max(0,_contentItems.indexOf(button));
            _renderContent('profile'); _setTopbarFocus(false);
        });
        const games = body.querySelector('.nav-achievement-game-list');
        if (games) games.scrollTop = state.gameScroll || 0;
        const bindGame = button => { button.onclick=()=>{
            const row = rows[Number(button.dataset.gameRow)];
            state.gameScroll = games.scrollTop;
            state.openGame = row.key;
            if (row.retro?.total) _requestSteamAchievements(row.key);
            else if (row.steam?.total) _requestSteamAchievements(row.steam.AppId);
            _renderContent('profile');
            focus('back');
            _contentItems[_contentIdx].dataset.enterTrophies = String(_steamAchievementRequest);
        }; };
        body.querySelectorAll('[data-game-row]').forEach(bindGame);
        const profileView = body.querySelector('.nav-achievements-profile');
        profileView.refreshTrophies = (data,retroChanged) => {
            const updated = _profileGameRows(library,state);
            // A late cover is presentation data. Keep the existing row, focus and scroll.
            if (retroChanged && updated.length === rows.length && updated.every((next,i) => {
                const previous = rows[i];
                if (previous.key !== next.key) return false;
                if (!next.retro) return true;
                const {art:a, igdbId:b, ...before} = previous.retro;
                const {art:c, igdbId:d, ...after} = next.retro;
                return JSON.stringify(before) === JSON.stringify(after);
            })) retroChanged = false;
            if (retroChanged && (games || selected?.retro)) {
                if (dialog?.open) { dialog.dataset.refreshOnClose='true'; return; }
                if (selected?.retro && updated.some(row=>row.key===selected.key)) {
                    _requestSteamAchievements(selected.key,0,true);
                    return;
                }
                const previous = _contentItems[_contentIdx];
                const key = previous?.dataset.steamFocus;
                const fallback = Math.max(0,rows.findIndex(row=>row.key===(selected?.key || key)));
                state.gameScroll = games?.scrollTop ?? state.gameScroll;
                closeDetail();
                _renderContent('profile');
                if (!_topbarFocus) {
                    focus(!selected && _contentItems.some(item=>item.dataset.steamFocus===key)
                        ? key : updated[Math.min(fallback,updated.length-1)]?.key || 'tab-gaming');
                    const item = _contentItems[_contentIdx];
                    if (item?.matches('[data-game-row]')) _revealInsideScrollContainer(item,item.parentElement,12,true);
                }
                return;
            }
            for (const next of updated) {
                const current = rows.find(row=>row.key===next.key || (row.historyId && row.historyId===next.historyId));
                const button = current && games?.querySelector('[data-game-row="'+rows.indexOf(current)+'"]');
                if (!current) {
                    if (!games) continue;
                    const index = rows.push(next)-1;
                    games.querySelector('.nav-achievement-empty')?.remove();
                    games.insertAdjacentHTML('beforeend',_profileGameRow(next,index,fmtSeconds));
                    const added = games.lastElementChild;
                    bindGame(added);
                    _bindSteamFocus(added,_contentItems.length);
                    _contentItems.push(added);
                    continue;
                }
                const old = current.steam, game = next.steam;
                if (button && next.retro && current.art !== next.art) {
                    const art = button.querySelector('.nav-profile-game-art');
                    art.querySelector('img')?.remove();
                    if (next.art) {
                        const img = new Image();
                        img.alt = '';
                        img.loading = 'lazy';
                        img.src = next.art;
                        art.append(img);
                    }
                }
                if (button && current.minutes!==next.minutes) button.querySelector('.nav-profile-game-title small').textContent=next.minutes?fmtSeconds(next.minutes*60):_t('steam.zeroHours');
                Object.assign(current,next);
                if (!game || (old?.AppId===game.AppId && old?.unlocked===game.unlocked && old?.total===game.total &&
                    JSON.stringify(old?.medals)===JSON.stringify(game.medals))) continue;
                if (button) {
                    button.dataset.steamGame = game.AppId;
                    const progress = button.querySelector('.nav-game-progress');
                    progress.title = _gameProgress(next);
                    progress.setAttribute('aria-label',progress.title);
                    progress.innerHTML = game.total ? '<b>'+Math.floor(game.unlocked/game.total*100)+'%</b><progress aria-hidden="true" max="'+game.total+'" value="'+game.unlocked+'"></progress>' : '—';
                    button.querySelector('.nav-game-tier-list').innerHTML = _gameTiers(game);
                }
                if (selected===current) {
                    const header=profileView.querySelector('.nav-achievement-details header');
                    header.querySelector('p').textContent=_gameProgress(next);
                    header.querySelector('.nav-game-tier-list').innerHTML=_gameTiers(game);
                }
            }
            const detail = _steamAchievementDetail;
            if (games) {
                const buttons = [...games.querySelectorAll('[data-game-row]')];
                const byKey = new Map(buttons.map(button => [rows[Number(button.dataset.gameRow)].key,button]));
                const desired = updated.map(row => byKey.get(row.key)).filter(Boolean);
                if (desired.some((button,i)=>button!==buttons[i])) {
                    const active = document.activeElement;
                    const controller = _contentItems[_contentIdx];
                    const scroll = games.scrollTop;
                    desired.forEach((button,i)=>{
                        if (games.children[i]!==button) games.insertBefore(button,games.children[i] || null);
                    });
                    _contentItems = [...body.querySelectorAll('[data-steam-focus]:not([data-steam-focus=edit])')];
                    if (editButton) _contentItems.push(editButton);
                    if (_contentItems.includes(controller)) _contentIdx = _contentItems.indexOf(controller);
                    if (games.contains(active) && document.activeElement!==active) active.focus({preventScroll:true});
                    games.scrollTop = scroll;
                }
            }
            if (!detail || detail.pending || data.openApp!==_steamAchievementGame || !Array.isArray(data.detailItems)) return;
            const byId = new Map(data.detailItems.map(item=>[item.ApiName,item]));
            const loaded = new Set();
            detail.items.forEach((old,index)=>{
                loaded.add(old.ApiName);
                const item=byId.get(old.ApiName);
                if (!item || JSON.stringify(old)===JSON.stringify(item)) return;
                detail.items[index]=item;
                const card=profileView.querySelector('[data-steam-focus="trophy-'+index+'"]');
                if (!card) return;
                const template=document.createElement('template');
                template.innerHTML=_steamTrophyCard(item,index);
                const replacement=template.content.firstElementChild;
                card.className=replacement.className;
                card.replaceChildren(...replacement.childNodes);
            });
            detail.remaining=data.detailItems.filter(item=>!loaded.has(item.ApiName));
            detail.total=detail.items.length+detail.remaining.length;
        };
        const backButton = body.querySelector('[data-steam-focus=back]');
        if (backButton) backButton.onclick = () => {
            closeDetail();
            _renderContent('profile'); focus(selected.key);
            const item = _contentItems[_contentIdx];
            if (item.matches('[data-game-row]')) _revealInsideScrollContainer(item,item.parentElement);
        };
        body.querySelectorAll('[data-game-order]').forEach(button=>button.onclick=()=>{
            state.gameOrder = button.dataset.gameOrder;
            postToHost?.({action:'saveTrophyGameOrder',profileId:state.profileId,order:state.gameOrder});
            state.gameScroll = 0;
            dialog?.close();
            _renderContent('profile'); focus(compact ? body.querySelector('[data-game-row]')?.dataset.steamFocus || 'tab-gaming' : button.dataset.steamFocus);
        });
        body.querySelector('[data-steam-focus=connect]')?.addEventListener('click',()=>{
            _initialAccountSection='connections'; _settingsSubView='account'; _preserveSettingsSubViewOnce=true; _selectCat(CATS.findIndex(cat=>cat.id==='settings')); _setTopbarFocus(false);
        });
        const list = body.querySelector('.nav-achievement-detail-list');
        list?.addEventListener('scroll', () => {
            if (list.isConnected && list.scrollHeight-list.clientHeight-list.scrollTop < list.clientHeight/2) _loadMoreTrophies();
        }, {passive:true});
        let previewTimer;
        games?.addEventListener('focusin', event => {
            clearTimeout(previewTimer);
            const row = event.target.closest('[data-steam-game]');
            if (!row) return;
            previewTimer = setTimeout(() => {
                if (!row.isConnected || document.activeElement !== row) return;
                const id = Number(row.dataset.steamGame);
                const game = state.games.find(game => game.AppId === id);
                for (const item of game?.previewIcons || []) {
                    const src = trophyImage(item, id);
                    if (src) new Image().src = src;
                }
            }, 220);
        });
        (games||list)?.addEventListener('load', event => {
            if (event.target.tagName === 'IMG') event.target.hidden = false;
        }, true);
        (games||list)?.addEventListener('error', event => {
            if (event.target.tagName === 'IMG' && !event.target.closest('.nav-trophy-art')) event.target.hidden = true;
        }, true);
    }
    function _navigateSteamAchievements(key, repeat) {
        const active = _contentItems[_contentIdx];
        const back = document.querySelector('[data-steam-focus=back]');
        if ((key==='Escape' || key==='Backspace') && back) { back.click(); return true; }
        if (!active || !key.startsWith('Arrow')) return false;
        const direction = key.slice(5).toUpperCase();
        const tabs = _contentItems.filter(item=>item.dataset.profileTab);
        const edit = _contentItems.find(item=>item.dataset.steamFocus==='edit');
        const content = _contentItems.filter(item=>!item.dataset.profileTab && item!==edit);
        let target;
        if (active===edit) {
            if (direction==='UP') _setTopbarFocus(true);
            if (direction==='DOWN') target=tabs.find(item=>item.classList.contains('is-active'));
        } else if (tabs.includes(active)) {
            if (direction==='UP') { if(edit){_contentIdx=_contentItems.indexOf(edit);_updateContentFocus();}else _setTopbarFocus(true); return true; }
            target = direction==='DOWN'?(content.find(item=>item.dataset.gameOrder && item.getAttribute('aria-pressed')==='true') || content[0]):findSpatialCandidate(tabs,active,direction);
        } else if (active.hasAttribute('data-game-row')) {
            const games = active.parentElement.children;
            const index = Array.prototype.indexOf.call(games,active);
            const columns = getComputedStyle(active.parentElement).gridTemplateColumns.split(' ').length;
            if (direction==='LEFT' && index%columns>0) target=games[index-1];
            if (direction==='RIGHT' && index%columns<columns-1) target=games[index+1];
            if (direction==='UP') target=games[index-columns] || findSpatialCandidate(content.filter(item=>item.dataset.steamFocus?.startsWith('catalog-')),active,'UP') || content.find(item=>item.dataset.steamFocus?.startsWith('catalog-')) || content.find(item=>item.dataset.gameOrder && item.getAttribute('aria-pressed')==='true') || content.find(item=>item.dataset.steamFocus==='connect') || tabs.find(item=>item.classList.contains('is-active'));
            if (direction==='DOWN' && Math.floor(index/columns)<Math.floor((games.length-1)/columns))
                target=games[Math.min(index+columns,games.length-1)];
        } else if (active.matches('.nav-achievement-item') && (direction==='UP' || direction==='DOWN')) {
            const grid = active.parentElement;
            const columns = getComputedStyle(grid).gridTemplateColumns.split(' ').length;
            const index = Number(active.dataset.steamFocus.slice('trophy-'.length));
            if (direction==='UP') target = grid.children[index-columns] || back;
            else if (Math.floor(index/columns) < Math.floor((grid.childElementCount-1)/columns))
                target = grid.children[Math.min(index+columns,grid.childElementCount-1)];
            if (direction==='DOWN' && index+2*columns>=grid.childElementCount) _loadMoreTrophies();
        } else {
            target = findSpatialCandidate(content,active,direction);
            if (!target && direction==='UP') target = back && active!==back ? back : (tabs.find(item=>item.classList.contains('is-active')) || tabs.find(item=>item.dataset.profileTab==='gaming'));
            if (!target && direction==='DOWN' && !active.matches('[data-game-row],.nav-achievement-item'))
                target=content.find(item=>item.matches('[data-game-row],.nav-achievement-item'));
            if (active.matches('.nav-achievement-item') && _contentIdx>=_contentItems.length-5) _loadMoreTrophies();
        }
        if (target) {
            _contentIdx=_contentItems.indexOf(target);
            _updateContentFocus();
            const list=target.closest('.nav-profile-grid');
            if(list) {
                // XInput can arrive as discrete key presses even while held. Do not queue smooth
                // scrolling past the focused row when reversing direction or traversing many rows.
                const now = performance.now();
                const rapid = repeat || _libraryRapidNavigation || now - list.lastTrophyMove < 240;
                list.lastTrophyMove = now;
                _revealInsideScrollContainer(target,list,12,rapid);
            }
        }
        return true;
    }

    let _catalogPendingView = { profileId: '', requested: false, received: false, scroll: 0, items: [], adjustableGames: [] };
    window._invalidateCatalogPendingView = profileId => {
        if (!profileId || !_catalogPendingView.profileId || _sameId(profileId, _catalogPendingView.profileId)) {
            _catalogPendingView.requested = false;
        }
    };
    function _fallbackCatalogSnapshot() {
        const games = (_menuData.games || []).filter(item => item?.Name);
        const history = (_menuData.history || []).filter(item => item?.Name && Number(item.TotalPlaytimeMinutes) >= 1);
        const norm = s => String(s || '').normalize('NFD').replace(/[\u0300-\u036f]/g, '').replace(/[^a-z0-9]/gi, '').toLowerCase();
        const steamId = item => {
            if (Number(item?.SteamAppId) > 0) return Number(item.SteamAppId);
            if (item?.EmulatorId || item?.RomPath || String(item?.Source || '').toLowerCase() === 'emulator') return 0;
            const cmd = String(item?.LaunchCommand || '').trim() || String(item?.LaunchUrl || '');
            const app = Number(cmd.match(/^steam:\/\/(?:run|rungameid)\/(\d+)(?:\/|$)/i)?.[1]) || 0;
            const local = Number(item?.LocalSteamAppId) || 0;
            return app && local && app !== local ? 0 : app || local;
        };
        const items = [];
        const coveredGameIds = new Set();
        for (const h of history) {
            if (Number(h.IgdbId) > 0 || Number(h.SteamAppId) > 0) continue;
            const linked = h.LibraryGameKey ? games.find(g => g.Id === h.LibraryGameKey) : null;
            const n = norm(h.Name);
            const sameName = !linked && n ? games.filter(g => norm(g.Name) === n) : [];
            const uniqueLib = sameName.length === 1 ? sameName[0] : null;
            let origin = 'history';
            let matchedLibraryIgdbId = 0;
            if (linked) { coveredGameIds.add(linked.Id); origin = 'both'; }
            else if (uniqueLib) {
                if (Number(uniqueLib.IgdbId) > 0) { origin = 'history-unlinked-confirmed'; matchedLibraryIgdbId = Number(uniqueLib.IgdbId); }
                else if (steamId(uniqueLib) <= 0 && Number(uniqueLib.TotalPlaytimeMinutes || 0) === 0) {
                    coveredGameIds.add(uniqueLib.Id);
                    origin = 'split-pair';
                }
            }
            items.push({
                key: 'history:' + (h.Id || h.Name),
                gameId: linked?.Id || (origin === 'split-pair' ? uniqueLib?.Id || '' : ''),
                historyEntryId: h.Id || '',
                name: h.Name,
                minutes: Number(h.TotalPlaytimeMinutes) || 0,
                deferred: !!h.CatalogReviewDeferred,
                origin,
                matchedLibraryIgdbId,
                art: h.HistoryHorizontalLocalImage || h.HistoryHorizontalImageUrl || h.ProfileBannerLocalImage || h.ProfileBannerImageUrl || h.ShowcaseVerticalLocalImage || h.ShowcaseVerticalImageUrl || linked?.GridHorizontalStaticImage || linked?.GridHorizontalImage || ''
            });
        }
        for (const g of games) {
            if (!g.Id || coveredGameIds.has(g.Id) || Number(g.IgdbId) > 0 || steamId(g) > 0) continue;
            items.push({
                key: 'game:' + g.Id,
                gameId: g.Id,
                historyEntryId: '',
                name: g.Name,
                minutes: Number(g.TotalPlaytimeMinutes) || 0,
                deferred: !!g.CatalogReviewDeferred,
                origin: 'library',
                matchedLibraryIgdbId: 0,
                art: g.GridHorizontalStaticImage || g.GridHorizontalImage || g.HeroStaticImage || g.HeroImage || g.GridStaticImage || g.GridImage || ''
            });
        }
        const adjustableGames = history
            .filter(h => h.Id && Number(h.TotalPlaytimeMinutes) >= 1)
            .map(h => ({ targetId: h.Id, isHistory: true, name: h.Name, minutes: Number(h.TotalPlaytimeMinutes) || 0 }))
            .sort((a, b) => b.minutes - a.minutes);
        return { items, adjustableGames };
    }
    function _catalogViewState() {
        const profileId = String(window._doorpiCurrentUserId || _menuData.user?.Id || '');
        if (_catalogPendingView.profileId !== profileId) {
            _catalogPendingView = { profileId, requested: false, received: false, scroll: 0, items: [], adjustableGames: [] };
        }
        if (profileId && !_catalogPendingView.requested) {
            _catalogPendingView.requested = true;
            postToHost?.({ action: 'catalogPendingList', profileId });
        }
        if (!_catalogPendingView.received) {
            const fallback = _fallbackCatalogSnapshot();
            _catalogPendingView.items = fallback.items;
            _catalogPendingView.adjustableGames = fallback.adjustableGames;
        }
        return _catalogPendingView;
    }
    window.addEventListener('doorpi:catalog-pending-snapshot', event => {
        const data = event.detail || {};
        const profileId = String(window._doorpiCurrentUserId || _menuData.user?.Id || '');
        if (data.profileId && profileId && !_sameId(data.profileId, profileId)) return;
        if (_catalogPendingView.profileId !== profileId) {
            _catalogPendingView = { profileId, requested: true, received: true, scroll: 0, items: [], adjustableGames: [] };
        }
        _catalogPendingView.received = true;
        _catalogPendingView.requested = true;
        _catalogPendingView.items = Array.isArray(data.items) ? data.items : [];
        _catalogPendingView.adjustableGames = Array.isArray(data.adjustableGames) ? data.adjustableGames : [];
        if (window.isNavMenuOpen && CATS[_catIdx]?.id === 'profile' && _profileSubView === 'catalog') {
            const focusKey = _contentItems[_contentIdx]?.dataset.steamFocus || 'tab-catalog';
            const list = document.querySelector('.nav-achievement-game-list');
            if (list) _catalogPendingView.scroll = list.scrollTop;
            _renderContent('profile');
            if (!_topbarFocus) {
                const idx = _contentItems.findIndex(el => el.dataset.steamFocus === focusKey);
                _contentIdx = idx >= 0 ? idx : Math.max(0, _contentItems.findIndex(el => el.dataset.steamFocus === 'tab-catalog'));
                _updateContentFocus();
            }
        }
    });
    function _catalogItemSubtitle(item, fmtSeconds) {
        const mins = Math.max(0, Number(item.minutes) || 0);
        const hours = mins > 0 ? fmtSeconds(mins * 60) : '';
        if (item.deferred) return (hours ? hours + ' · ' : '') + 'Indisponível · selecione para revisar';
        if (item.origin === 'split-pair') return `${hours || '0 min'} no histórico · separado da biblioteca`;
        if (item.origin === 'history-unlinked-confirmed')
            return `${hours || '0 min'} no histórico · homônimo na biblioteca (IGDB ${item.matchedLibraryIgdbId})`;
        if (item.origin === 'history') return `${hours || '0 min'} · histórico sem ID`;
        if (item.origin === 'both') return `${hours || '0 min'} · biblioteca e histórico sem ID`;
        return (hours ? hours + ' · ' : '') + 'Biblioteca · IGDB pendente';
    }
    function _renderProfileCatalog(body, library, fmtSeconds, entry) {
        const gamesFirst = entry === 'games';
        const compact = gamesFirst || entry === 'cards' || entry === 'standard';
        const state = _catalogViewState();
        const tabs = [...(gamesFirst ? [] : [['overview', 'navProfileOverview']]), ['gaming', 'navGames'], ['film-series', 'navFilmsSeries'], ['streaming', 'navStreamingVideos'], ['music', 'navMusic'], ['catalog', 'navIgdbLinks']];
        const items = state.items || [];
        const activePending = items.filter(item => !item.deferred);
        const adjustable = state.adjustableGames || [];
        const summary = activePending.length > 0
            ? `${activePending.length} ${activePending.length === 1 ? 'registro sem vínculo confirmado' : 'registros sem vínculo confirmado'}`
            : _t('navIgdbLinksAllOk', 'Todos os registros ativos possuem identidade vinculada.');
        const actionsMarkup = [
            activePending.length > 0
                ? `<button type="button" class="nav-steam-sync-button" data-steam-focus="catalog-review-all" tabindex="-1">${_esc(_t('navIgdbIdentifyPending', 'Identificar pendentes'))}</button>`
                : '',
            adjustable.length > 0
                ? `<button type="button" class="nav-steam-sync-button" data-steam-focus="catalog-repair-hours" tabindex="-1">${_esc(_t('navIgdbRepairHours', 'Corrigir horas'))}</button>`
                : ''
        ].filter(Boolean).join('');
        const rowsMarkup = items.map((item, index) => {
            const initials = String(item.name || '?').trim().slice(0, 2).toLocaleUpperCase();
            const actionLabel = item.deferred ? _t('navIgdbReopen', 'Revisar') : _t('navIgdbLinkAction', 'Vincular');
            return `<button type="button" class="nav-achievement-game" data-game-row="${index}" data-steam-focus="${_esc(item.key)}" tabindex="-1">
                <span class="nav-profile-game-art" aria-hidden="true"><i>${_esc(initials)}</i>${item.art ? `<img loading="lazy" alt="" src="${_esc(item.art)}">` : ''}</span>
                <span class="nav-profile-game-title"><strong>${_esc(item.name)}</strong><small>${_esc(_catalogItemSubtitle(item, fmtSeconds))}</small></span>
                <span class="nav-game-progress"><b>${_esc(actionLabel)}</b></span>
                <span class="nav-game-tier-list"></span></button>`;
        }).join('');
        body.innerHTML = `<div class="nav-unified-profile nav-achievements-profile${entry === 'standard' ? ' profile-standard' : ''}">
            <header class="nav-unified-identity">${_profileIdentityMarkup()}${compact ? '<button class="nav-unified-edit" id="btnEditProfileHub" data-steam-focus="edit" tabindex="-1">' + _esc(_t('navEditProfileBtn')) + '</button>' : ''}</header>
            <nav class="nav-unified-tabs" aria-label="${_esc(_t('navProfileSections'))}">${tabs.map(([id, label]) => `<button class="nav-unified-tab${id === 'catalog' ? ' is-active' : ''}" data-profile-tab="${id}" data-steam-focus="tab-${id}" tabindex="-1">${_esc(_t(label))}</button>`).join('')}</nav>
            <section class="nav-achievement-games">
                <header>
                    <div class="nav-steam-games-heading"><div><h3>${_esc(_t('navIgdbLinksHeading', 'Vínculos pendentes no IGDB'))}</h3><small role="status" aria-live="polite">${_esc(summary)}</small></div></div>
                    <div class="nav-game-sort">${actionsMarkup}</div>
                </header>
                <div class="nav-achievement-game-list nav-profile-grid">${rowsMarkup || `<p class="nav-achievement-empty">${_esc(_t('navIgdbNoPendingItems', 'Nenhum jogo da biblioteca ou do histórico está sem identificação no IGDB.'))}</p>`}</div>
            </section></div>`;
        _bindProfileFavorites(body, library, fmtSeconds);
        _contentItems = [...body.querySelectorAll('[data-steam-focus]:not([data-steam-focus=edit])')];
        const editButton = body.querySelector('[data-steam-focus=edit]');
        if (editButton) _contentItems.push(editButton);
        _contentItems.forEach(_bindSteamFocus);
        editButton?.addEventListener('click', _openProfileEditor);
        body.querySelectorAll('[data-profile-tab]').forEach(button => {
            button.onclick = () => {
                if (button.dataset.profileTab === 'catalog') return;
                _profileCardReturn = null;
                _profileSubView = button.dataset.profileTab === 'overview' ? null : button.dataset.profileTab;
                _contentIdx = Math.max(0, _contentItems.indexOf(button));
                _renderContent('profile');
                _setTopbarFocus(false);
            };
        });
        const list = body.querySelector('.nav-achievement-game-list');
        if (list) {
            list.scrollTop = state.scroll || 0;
            list.addEventListener('error', event => {
                if (event.target.tagName === 'IMG') event.target.hidden = true;
            }, true);
        }
        body.querySelector('[data-steam-focus="catalog-review-all"]')?.addEventListener('click', () => {
            if (list) state.scroll = list.scrollTop;
            postToHost?.({ action: 'catalogReviewOpen', profileId: state.profileId, all: true });
        });
        body.querySelector('[data-steam-focus="catalog-repair-hours"]')?.addEventListener('click', () => {
            window.DoorpiSocialUi?.openPlaytimeRepair?.(state.adjustableGames);
        });
        body.querySelectorAll('[data-game-row]').forEach(button => {
            button.onclick = () => {
                const item = items[Number(button.dataset.gameRow)];
                if (!item) return;
                if (list) state.scroll = list.scrollTop;
                postToHost?.({
                    action: 'catalogReviewOpen',
                    profileId: state.profileId,
                    historyEntryId: item.historyEntryId || '',
                    gameId: item.gameId || ''
                });
            };
        });
    }
