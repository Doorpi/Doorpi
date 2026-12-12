    let profileSaveReturnCard;

    document.getElementById('ctxProfileSaves').onclick = () => {
        const card = _ctxCard;
        _closeCtxMenu({ restoreFocus: false });
        openProfileSavePanel(card);
    };

    function openProfileSavePanel(card) {
        const id = card?.dataset.id || card?.dataset.gameId || card?.dataset.launchUrl || card?.dataset.path;
        if (!id) return;
        profileSaveReturnCard = card;
        postToHost({ action: 'profileSavePanel', id });
    }

    window.renderProfileSavePanel = function (data) {
        const previous = document.getElementById('profileSaveDialog');
        if (previous?.open) previous.close();
        previous?.remove();

        const dialog = document.createElement('dialog');
        dialog.id = 'profileSaveDialog';
        dialog.className = 'profile-save-dialog';
        dialog.setAttribute('aria-labelledby', 'profileSaveHeading');
        dialog.setAttribute('aria-describedby', 'profileSaveDescription');
        dialog.innerHTML = `
            <header class="profile-save-heading">
                <span data-save-kicker></span>
                <h2 id="profileSaveHeading"></h2>
                <p id="profileSaveDescription"></p>
            </header>
            <div class="profile-save-details"></div>
            <div class="profile-save-actions"></div>
            <footer class="profile-save-hints">
                <span class="gp-hint-item"><span class="gp-face-btn gp-a" aria-hidden="true">A</span><span data-save-confirm></span></span>
                <span class="gp-hint-item"><span class="gp-face-btn gp-b" aria-hidden="true">B</span><span data-save-back></span></span>
            </footer>`;
        const find = selector => dialog.querySelector(selector);
        const details = find('.profile-save-details');
        const list = find('.profile-save-actions');
        const close = value => dialog.close(value ?? '');
        const send = (action, extra = {}) => postToHost({ action, id: data.id, profile: data.profile, ...extra });
        const addAction = (key, click, { note, danger = false, stamp } = {}) => {
            const button = document.createElement('button');
            button.type = 'button';
            button.className = 'profile-save-action';
            if (danger) button.classList.add('is-danger');
            const copy = document.createElement('span');
            const title = document.createElement('strong');
            title.textContent = stamp ? t(key) + " (" + stamp + ")" : t(key);
            copy.append(title);
            if (note) {
                const caption = document.createElement('small');
                caption.textContent = t(note);
                copy.append(caption);
            }
            button.append(copy);
            button.addEventListener('click', click);
            list.append(button);
        };

        const addDetail = (labelKey, value) => {
            if (!value) return;
            const block = document.createElement('div');
            block.className = 'profile-save-detail';
            const label = document.createElement('span');
            const text = document.createElement('p');
            label.textContent = t(labelKey);
            text.textContent = value;
            block.append(label, text);
            details.append(block);
        };

        find('[data-save-kicker]').textContent = data.name || t('profileSavesTitle');
        find('#profileSaveHeading').textContent = t(data.titleKey || 'profileSavesTitle');
        find('#profileSaveDescription').textContent = t(data.bodyKey || (data.intro ? 'profileSavesIntro'
            : data.folder ? (data.owner ? 'profileSavesActive' : 'profileSavesManaged') : 'profileSavesInactive'));
        find('[data-save-confirm]').textContent = t('hintConfirm');
        find('[data-save-back]').textContent = t('hintBack');
        addDetail('profileSavesFolderLabel', data.folder);
        addDetail('profileSavesTechnicalDetails', data.detail);

        let handingOff = false;
        if (data.ticket) {
            data.choices.forEach((choice, index) => addAction(choice.key, () => close(String(index)), choice));
        } else if (data.intro) {
            addDetail('profileSavesCloudLabel', t('profileSavesCloudNote'));
            addAction('profileSavesContinue', () => send('profileSaveIntroDone'));
            addAction('btnBackLabel', () => close());
        } else {
            if (!data.folder) {
                addAction('profileSavesChoose', () => {
                    handingOff = true;
                    close();
                    send('configureGameSaves');
                }, { note: 'profileSavesChooseNote' });
                addAction('profileSavesSearch', () => send('profileSaveSearch'));
            } else {
                addAction("saveReset", () => { handingOff = true; close(); send("resetGameSaves"); }, { danger:true });
                if (data.owner)
                addAction('profileSavesDisable', () => {
                    handingOff = true;
                    close();
                    send('configureGameSaves');
                }, { danger: true });
            }
            addAction('btnBackLabel', () => close());
        }

        dialog.addEventListener('cancel', event => { event.preventDefault(); close(); });
        dialog.addEventListener('close', () => {
            if (data.ticket) send('profileSaveAnswer', { ticket: data.ticket, answer: dialog.returnValue });
            dialog.remove();
            if (!handingOff && !data.ticket && !document.getElementById('profileSaveDialog'))
                profileSaveReturnCard?.focus();
        });
        dialog.addEventListener('keydown', event => {
            if (event.key === 'Backspace') {
                event.preventDefault();
                event.stopPropagation();
                close();
                return;
            }
            if (/^Arrow(Up|Down|Left|Right)$/.test(event.key)) {
                event.preventDefault();
                event.stopPropagation();
                if (event.key === 'ArrowUp' || event.key === 'ArrowDown')
                    dialog.moveSaveFocus(event.key === 'ArrowUp' ? -1 : 1);
            }
        });
        dialog.moveSaveFocus = delta => {
            const items = [...list.querySelectorAll('button')];
            const index = items.indexOf(document.activeElement);
            items[Math.max(0, Math.min(items.length - 1, index + delta))]?.focus();
        };
        document.body.append(dialog);
        dialog.showModal();
        (list.querySelector('button:not(.is-danger)') || list.querySelector('button'))?.focus();
    };

    window.showProfileSaveStatus = function (key, detail) {
        let panel = document.getElementById('profileSaveStatus');
        if (!key) { panel?.remove(); return; }
        const text = detail ? t(key, detail) : t(key);
        if (document.getElementById('gameLaunchOverlay')?.classList.contains('doorpi-game-closing')) {
            panel?.remove();
            const status = document.getElementById('overlayStatusText');
            if (status) status.textContent = text;
            return;
        }
        if (!panel) {
            panel = document.createElement('div');
            panel.id = 'profileSaveStatus';
            panel.className = 'profile-save-status';
            panel.innerHTML = '<div role="status"><i aria-hidden="true"></i><span></span></div>';
            document.body.append(panel);
        }
        panel.querySelector('span').textContent = text;
    };
