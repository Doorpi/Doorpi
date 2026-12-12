    function classListFrom(value) {
        return String(value || '').split(/\s+/).map(item => item.trim()).filter(item => /^[a-zA-Z0-9_-]+$/.test(item));
    }

    function injectStyles() {
        if (!document.head || document.getElementById('doorpiIntroSystemStyles')) return;
        const style = document.createElement('style');
        style.id = 'doorpiIntroSystemStyles';
        style.textContent = __doorpiCss("injected-styles/intro-system/doorpi-intro-system-styles.css");
        document.head.appendChild(style);
    }

    function revealMainSystemUI() {
        const ui = document.getElementById('doorpi-app-ui');
        if (ui && ui.style.display === 'none') {
            ui.style.display = 'block';
            void ui.offsetWidth;
            ui.style.opacity = '1';
            document.body.style.background = '#0b1232';
        }
    }

    function flushWaiters() {
        const waiters = state.waiters.splice(0);
        for (const waiter of waiters) { try { waiter(); } catch (err) { } }
    }

    function isElementReady(el) {
        if (!el) return false;
        const style = window.getComputedStyle?.(el);
        if (style && (style.display === 'none' || style.visibility === 'hidden')) return false;
        return el.offsetWidth > 0 && el.offsetHeight > 0;
    }

    function isInitialUiReadyForSkip() {
        if (state.pendingInitialDestination) return true;
        if (window.__doorpiInitialUiReady === true) return true;
        if (window._doorpiUserSessionReady === true) return true;
        if (isElementReady(document.getElementById('doorpiUserPicker'))) return true;
        if (isElementReady(document.getElementById('setupContainer'))) return true;
        return false;
    }

    function isInitialDestinationVisible() {
        return isElementReady(document.getElementById('doorpiUserPicker')) ||
            isElementReady(document.getElementById('setupContainer')) || window._doorpiUserSessionReady === true;
    }

    function isConsoleShellMode() {
        return Number(state.bootMode || window.__doorpiBootMode || 0) === 2;
    }

    function isNativeIntroMode() {
        return state.nativeIntro === true || window.__doorpiUseNativeIntro === true;
    }

    function isConsoleShellPending() {
        return isConsoleShellMode() && state.consoleExplorerReady !== true && window.__doorpiConsoleShellExplorerReady !== true;
    }

    function isConsoleShellSkipPending() {
        return isConsoleShellMode() &&
            state.consoleExplorerReady !== true &&
            window.__doorpiConsoleShellExplorerReady !== true &&
            state.consoleIntroSkippable !== true &&
            window.__doorpiConsoleShellIntroSkippable !== true;
    }

    function needsSystemPrepWait() {
        return isConsoleShellPending();
    }

    function getSystemPrepText() {
        const lang = String(navigator.language || navigator.userLanguage || '').toLowerCase();
        if (lang.startsWith('pt')) {
            return {
                title: 'Preparando sistema',
                subtitle: 'Aguardando ambiente do Windows'
            };
        }
        return {
            title: 'Preparing system',
            subtitle: 'Waiting for Windows environment'
        };
    }

    function showSystemPrepOverlay() {
        let overlay = state.systemPrepOverlay || document.getElementById('doorpiIntroSystemPrep');
        if (!overlay) {
            const text = getSystemPrepText();
            overlay = document.createElement('div');
            overlay.id = 'doorpiIntroSystemPrep';
            overlay.innerHTML = `
                <div class="prep-spinner" aria-hidden="true"></div>
                <div class="prep-title">${text.title}</div>
                <div class="prep-sub">${text.subtitle}</div>
            `;
            document.body.appendChild(overlay);
        }
        state.systemPrepOverlay = overlay;
        overlay.style.display = 'flex';
        requestAnimationFrame(() => overlay.classList.add('visible'));
    }

    function hideSystemPrepOverlay() {
        const overlay = state.systemPrepOverlay || document.getElementById('doorpiIntroSystemPrep');
        if (!overlay) return;
        overlay.classList.remove('visible');
        setTimeout(() => {
            if (!overlay.classList.contains('visible')) overlay.remove();
        }, 240);
        state.systemPrepOverlay = null;
    }

    function notifyHostIntroReadyForFocus(reason) {
        const send = () => {
            try {
                window.chrome?.webview?.postMessage(JSON.stringify({
                    action: 'introSystemReadyForFocus',
                    reason: String(reason || 'complete')
                }));
            } catch { }
        };

        requestAnimationFrame(() => requestAnimationFrame(send));
    }

    function finalizeIntroCompletion(reason) {
        if (state.finishDispatched) return;
        state.finishDispatched = true;
        window._doorpiIntroInputBlockUntil = performance.now() + 450;
        window.quarantineDoorpiGamepadActions?.(600);
        hideSystemPrepOverlay();
        if (!state.handoffActive) {
            revealMainSystemUI();
        }
        flushWaiters();
        window.dispatchEvent(new CustomEvent('doorpi:intro-complete', { detail: { reason } }));
        notifyHostIntroReadyForFocus(reason);
    }

    function completeIntro(reason = 'complete', immediate = false) {
        if (state.completed) return;
        state.completed = true;
        window.clearTimeout(state.completeTimer);

        const iframe = state.iframe;
        const surface = document.getElementById('doorpiBootCurtain') || iframe;
        if (surface && state.config?.customVideo && reason === 'message' && !immediate &&
            !window.matchMedia?.('(prefers-reduced-motion: reduce)').matches && !needsSystemPrepWait()) {
            revealAfterCustomIntro(surface, iframe, reason);
            return;
        }
        // The destination is already composed behind the iframe. Skip uses the
        // same short dissolve as completion instead of tearing away the cover.
        const pickerReady = isElementReady(document.getElementById('doorpiUserPicker'));
        const reducedMotion = window.matchMedia?.('(prefers-reduced-motion: reduce)').matches;
        const fadeMs = reducedMotion || immediate ? 0
            : reason === 'skip' ? 180
            : Math.max(0, Number(state.config?.exitFadeMs ?? (pickerReady ? 320 : 520)));
        const fromHandoff = state.config?.revealOnHandoff && reason === 'message';
        window._doorpiIntroInputBlockUntil = performance.now() + fadeMs + 450;

        const finish = () => {
            // Keep the final musical decay under the picker. Skips silence it immediately.
            if (surface && iframe && (state.config?.preparedPlayback || fromHandoff) && !state.config.customVideo && reason === 'message') {
                surface.style.visibility = 'hidden';
                window.setTimeout(() => surface.remove(), 2600);
            } else {
                surface?.remove();
            }
            state.iframe = null;
            if (needsSystemPrepWait()) {
                showSystemPrepOverlay();
                return;
            }
            finalizeIntroCompletion(reason);
        };

        const fadeOut = () => {
            if (!surface || fadeMs <= 0) { finish(); return; }
            window._doorpiIntroInputBlockUntil = performance.now() + fadeMs + 450;
            surface.style.transition = `opacity ${fadeMs}ms cubic-bezier(.4,0,.2,1)`;
            surface.style.opacity = '0';
            surface.style.pointerEvents = 'none';
            window.setTimeout(finish, fadeMs);
        };

        if (fromHandoff && fadeMs > 0 && !needsSystemPrepWait() && !isInitialDestinationVisible()) {
            showPendingIntroSetup();
            afterInitialDestinationPaint(fadeOut, 900);
        } else fadeOut();
    }

    function afterInitialDestinationPaint(reveal, maxWait) {
        const deadline = performance.now() + maxWait;
        const check = () => {
            if (!isInitialDestinationVisible() && performance.now() < deadline) {
                setTimeout(check, 30);
                return;
            }
            requestAnimationFrame(() => requestAnimationFrame(reveal));
        };
        check();
    }

    function revealAfterCustomIntro(surface, iframe, reason) {
        // The player has already faded to the same black as the curtain.
        if (iframe !== surface) iframe?.remove();
        surface.style.background = '#020309';
        state.iframe = null;
        state.customRevealActive = true;
        revealMainSystemUI();
        showPendingIntroSetup();
        window._doorpiIntroInputBlockUntil = performance.now() + 1380;
        afterInitialDestinationPaint(() => {
            surface.style.transition = 'opacity 360ms ease-out';
            surface.style.opacity = '0';
            setTimeout(() => {
                surface.remove();
                state.customRevealActive = false;
                finalizeIntroCompletion(reason);
            }, 360);
        }, 1000);
    }

    function showPendingIntroSetup() {
        const open = state.pendingSetup;
        state.pendingSetup = null;
        open?.();
    }

