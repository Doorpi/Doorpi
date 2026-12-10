    let _refreshStartupSettings;

    function _renderSettingsSystemStartupV2(body) {
        if (!document.getElementById('doorpiStartupSettingsStyles')) {
            const style = document.createElement('style');
            style.id = 'doorpiStartupSettingsStyles';
            style.textContent = __doorpiCss("injected-styles/nav-menu/startup-settings.css");
            document.head.append(style);
        }

        const label = key => _esc(_t(key));
        const modes = [
            ['bootModeNone', 'sysBootModeManual', 'sysBootModeManualDesc'],
            ['bootModeRun', 'sysBootModeWindows', 'sysBootModeWindowsDesc'],
            ['bootModeShell', 'sysBootModeConsole', 'sysBootModeConsoleDesc']
        ];
        const row = (id, title, detail, indicator, attrs = '') => `
            <button id="${id}" class="startup-row" type="button" data-startup-nav tabindex="-1" ${attrs}>
                <span class="startup-row-copy"><strong>${label(title)}</strong>${detail ? `<small>${label(detail)}</small>` : ''}</span>
                ${indicator}
            </button>`;
        const arrow = '<span class="startup-link-arrow" aria-hidden="true">↗</span>';
        const toggle = '<span class="startup-switch" aria-hidden="true"></span>';
        const tipRow = (id, title, detail) => `
            <button id="${id}" class="startup-tip-link" type="button" data-startup-nav tabindex="-1">
                <span class="startup-tip-link-copy"><strong>${label(title)}</strong>${detail ? `<small>${label(detail)}</small>` : ''}</span>
                ${arrow}
            </button>`;

        body.innerHTML = `
            <section class="startup-settings" id="startupSettings" aria-labelledby="startupTitle">
                <header class="nav-settings-subheader">
                    <button type="button" class="nav-back-btn" id="setBackSystemStartup" data-startup-nav tabindex="-1">‹ ${label(_settingsReturnToRoot ? 'navSettings' : 'navSetSystem')}</button>
                    <h2 id="startupTitle">${label('sysStartupTitle')}</h2>
                </header>

                <div class="startup-section" aria-labelledby="startupModesTitle">
                    <h3 id="startupModesTitle">${label('sysBootModeLabel')}</h3>
                    <div class="startup-rows">
                        ${modes.map(([id, title, detail], mode) => row(id, title, detail,
                            '<span class="startup-mode-state"><span class="startup-current" hidden></span><span class="startup-radio" aria-hidden="true"></span></span>',
                            `data-mode="${mode}" aria-pressed="false"`)).join('')}
                    </div>
                </div>

                <div class="startup-section" id="bootOptions" aria-labelledby="startupOptionsTitle" hidden>
                    <div class="startup-section-heading">
                        <h3 id="startupOptionsTitle">${label('sysBootConsoleOptions')}</h3>
                        <p id="bootAccount" hidden></p>
                    </div>
                    <div class="startup-rows">
                        ${row('bootAuto', 'sysBootAutoSignIn', 'sysBootAutoSignInDetail', toggle, 'role="switch" aria-checked="false"')}
                        ${row('bootHide', 'sysBootHideWelcome', 'sysBootHideWelcomeDetail', toggle, 'role="switch" aria-checked="false"')}
                    </div>
                    <p class="startup-note" id="bootExternalAccount" hidden></p>
                    <p class="startup-note" id="bootAutoNotice" hidden>${label('sysBootAutoSignInNotice')}</p>
                </div>

                <div class="startup-apply">
                    <button type="button" id="bootApply" data-startup-nav tabindex="-1" aria-disabled="true" aria-describedby="bootStatus">${label('sysBootApply')}</button>
                    <div id="bootResult" role="status" aria-live="polite" aria-atomic="true">
                        <span id="bootStatus"></span>
                        <small id="bootFailureDetail" hidden></small>
                    </div>
                </div>

                <aside class="startup-section startup-tips" id="startupWindows" aria-labelledby="startupWindowsTitle" hidden>
                    <h3 id="startupWindowsTitle">
                        <button type="button" id="startupTipsToggle" data-startup-nav tabindex="-1"
                                aria-expanded="false" aria-controls="startupTipsContent">
                            ${label('sysBootWindowsSettings')}
                            <span class="startup-disclosure" aria-hidden="true"></span>
                        </button>
                    </h3>
                    <div id="startupTipsContent" hidden>
                        <div class="startup-tip-links">
                            ${tipRow('navCardSignIn', 'sysBootNoticeBtn', null)}
                            ${tipRow('bootAccountSettings', 'sysBootManageAccount', null)}
                            ${tipRow('navCardTaskbar', 'sysTaskbarNoticeBtn', 'sysTaskbarNoticeText')}
                            ${tipRow('navCardGameBar', 'sysGameBarNoticeBtn', 'sysGameBarNoticeText')}
                        </div>
                        <div class="startup-shortcuts">
                            <span class="nav-shortcut-row"><span>${label('sysDoorpiReturnShortcut')}</span>${_doorpiReturnShortcutHtml()}</span>
                            <span class="nav-shortcut-row"><span>${label('sysWindowSwitcherShortcut')}</span>${_doorpiTaskSwitcherShortcutHtml()}</span>
                            <small>${label('sysWindowSwitcherHint')}</small>
                        </div>
                    </div>
                </aside>
            </section>`;

        _decorateDoorpiReturnShortcut(body);
        const root = body.querySelector('#startupSettings');
        const find = id => root.querySelector('#' + id);
        const apply = find('bootApply');
        const result = find('bootResult');
        const automatic = find('bootAuto');
        const welcome = find('bootHide');
        const setText = (element, text) => { if (text !== element.textContent) element.textContent = text; };
        let draft = null;
        let submitted = false;
        let awaitingSettings = true;
        let readFailure = '';
        let feedback = null;
        const current = () => ({
            mode: window._doorpiBootMode ?? 0,
            automatic: !!(window._doorpiBootOptions?.owned || window._doorpiBootOptions?.external),
            hide: !!window._doorpiBootOptions?.hide
        });
        const dirty = (saved, next) => saved.mode !== next.mode ||
            (next.mode === 2 && (saved.automatic !== next.automatic || saved.hide !== next.hide));

        const refresh = reply => {
            if (!root.isConnected) return;
            if (reply?.optionsIncluded) {
                awaitingSettings = false;
                readFailure = reply.options ? '' : reply.message || '';
                if (!reply.bootBusy && (submitted || !draft) && reply.bootResult) {
                    submitted = false;
                    if (reply.bootResult !== 'failed') draft = null;
                    feedback = { state: reply.bootResult, message: reply.message };
                }
            }
            const settings = window._doorpiBootOptions;
            const saved = current();
            const next = draft && settings?.external ? { ...draft, automatic: true } : draft ?? saved;
            const busy = submitted || window._doorpiBootBusy === true;
            const changed = !awaitingSettings && !!settings && dirty(saved, next);
            const restore = saved.mode === 2 && next.mode !== 2;
            const canRetry = !awaitingSettings && !settings;
            root.dataset.applying = String(busy);

            root.querySelectorAll('[data-mode]').forEach(button => {
                const mode = Number(button.dataset.mode);
                button.setAttribute('aria-pressed', String(mode === next.mode));
                button.setAttribute('aria-disabled', String(busy));
                const marker = button.querySelector('.startup-current');
                const state = mode === saved.mode && !awaitingSettings ? 'sysBootCurrent' : changed && mode === next.mode ? 'sysBootPending' : '';
                marker.hidden = !state;
                setText(marker, state ? _t(state) : '');
            });

            find('bootOptions').hidden = next.mode !== 2;
            find('startupWindows').hidden = next.mode === 0;
            find('navCardSignIn').hidden = next.mode !== 2;
            find('bootAccountSettings').hidden = next.mode !== 2;
            root.querySelectorAll('.startup-tip-link').forEach(link => link.setAttribute('aria-disabled', String(busy)));
            find('bootAccount').hidden = !settings?.account;
            setText(find('bootAccount'), settings?.account ? _t('sysBootAccount', '', settings.account) : '');
            find('bootExternalAccount').hidden = !settings?.external;
            setText(find('bootExternalAccount'), settings?.external
                ? _t('sysBootExternalAccount', '', settings.configuredAccount || _t('sysBootWindowsAccount')) : '');
            find('bootAutoNotice').hidden = !next.automatic || !!settings?.external;
            automatic.setAttribute('aria-checked', String(next.automatic));
            automatic.setAttribute('aria-disabled', String(busy || awaitingSettings || !settings || !!settings.external));
            welcome.setAttribute('aria-checked', String(next.hide));
            welcome.setAttribute('aria-disabled', String(busy || awaitingSettings || !settings));
            apply.setAttribute('aria-disabled', String(busy || !(changed || canRetry)));
            setText(apply, _t(busy ? 'sysBootApplying' : canRetry ? 'sysBootRetryRead' : restore ? 'sysBootRestoreApply' : 'sysBootApply'));

            const status = busy ? ['busy', 'sysBootAwaitWindows']
                : awaitingSettings ? ['idle', 'sysBootReading']
                : !settings ? ['failed', 'sysBootReadFailed']
                : feedback?.state === 'failed' ? ['failed', 'sysBootApplyFailed']
                : feedback?.state === 'partial' ? ['partial', 'sysBootWelcomeUnavailable']
                : feedback?.state === 'restored' ? ['saved', 'sysBootRestored']
                : feedback?.state === 'saved' ? ['saved', 'sysBootApplied']
                : changed ? ['pending', restore ? 'sysBootRestorePending' : 'sysBootPendingDetails']
                : ['idle', 'sysBootNoChanges'];
            result.dataset.state = status[0];
            setText(find('bootStatus'), _t(status[1]));
            const failure = find('bootFailureDetail');
            const failureMessage = settings ? feedback?.message : readFailure;
            failure.hidden = status[0] !== 'failed' || !failureMessage;
            setText(failure, failure.hidden ? '' : failureMessage);

            const active = document.activeElement;
            _wireSystemItems(root, ['[data-startup-nav]:is(:not([aria-disabled="true"]), :focus)']);
            for (const item of root.querySelectorAll('[aria-disabled="true"]')) {
                item.onmouseenter = null;
                if (item !== active) item.classList.remove('nav-focused-el');
            }
            if (reply && active === document.body && !_topbarFocus && window.isNavMenuOpen)
                _updateContentFocus();
        };

        root.addEventListener('focusout', event => {
            // Keep a disabled row stable while it has focus, then skip it on the way back.
            if (event.target.matches('[data-startup-nav][aria-disabled="true"]')) queueMicrotask(() => refresh());
        });
        const tips = find('startupTipsToggle');
        tips.onclick = () => {
            const content = find('startupTipsContent');
            content.hidden = !content.hidden;
            tips.setAttribute('aria-expanded', String(!content.hidden));
            refresh();
        };
        _refreshStartupSettings = refresh;
        find('setBackSystemStartup').onclick = () => _returnFromSystemDetail(_settingsReturnToRoot ? 'setStartup' : 'setSystemStartup');
        root.querySelectorAll('[data-mode]').forEach(button => {
            button.onclick = () => {
                if (button.getAttribute('aria-disabled') === 'true') return;
                const saved = current();
                draft = { ...(draft ?? saved), mode: Number(button.dataset.mode) };
                if (draft.mode === 2 && saved.mode !== 2 && !draft.hideTouched) draft.hide = true;
                feedback = null;
                refresh();
            };
        });
        for (const [button, key] of [[automatic, 'automatic'], [welcome, 'hide']]) {
            button.onclick = () => {
                if (button.getAttribute('aria-disabled') === 'true') return;
                draft ??= current();
                draft[key] = !draft[key];
                if (key === 'hide') draft.hideTouched = true;
                feedback = null;
                refresh();
            };
        }
        apply.onclick = () => {
            if (apply.getAttribute('aria-disabled') === 'true') return;
            if (!window._doorpiBootOptions) {
                awaitingSettings = true;
                refresh();
                postToHost({ action: 'requestBootMode' });
                return;
            }
            if (!draft) return;
            submitted = true;
            feedback = null;
            refresh();
            postToHost({ action: 'setBootMode', mode: draft.mode, automatic: draft.automatic, hideWelcome: draft.hide });
        };
        for (const [id, action] of [
            ['bootAccountSettings', 'openAccountSettings'], ['navCardSignIn', 'openSignInOptions'],
            ['navCardTaskbar', 'openTaskbarSettings'], ['navCardGameBar', 'openXboxGameBarSettings']
        ]) find(id).onclick = () => {
            if (find(id).getAttribute('aria-disabled') !== 'true')
                _showDesktopWarning('settings', () => postToHost({ action }));
        };

        _contentIdx = (window._doorpiBootMode ?? 0) + 1;
        refresh();
        postToHost({ action: 'requestBootMode' });
    }
