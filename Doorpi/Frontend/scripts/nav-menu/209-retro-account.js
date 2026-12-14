    // Original pixel trophy. Account verification uses only the public control panel URL.
    const retroIcon = '<svg aria-hidden="true" viewBox="0 0 32 32" shape-rendering="crispEdges"><path fill="#a8662c" d="M7 4h18v2h6v9h-3v3h-6v2h-3v4h5v5H8v-5h5v-4h-3v-2H4v-3H1V6h6z"/><path fill="#ffcc5c" d="M7 3h18v2h6v9h-3v3h-7v2h-3v4h5v3H9v-3h5v-4h-3v-2H4v-3H1V5h6z"/><path fill="#26395a" d="M4 8h3v5H4zm21 0h3v5h-3zM9 27h14v3H9z"/><path fill="#fff2bf" d="M8 3h15v2H8zm2 4h2v6h-2zm5 1h2v2h2v2h-2v2h-2v-2h-2v-2h2z"/></svg>';

    function openRetroAccount({ open, close, show, focus, send, next, socialEnabled }) {
        const surface = open('RetroAchievements',
            '<div class="retro-link"><aside aria-hidden="true"></aside><div class="retro-fields">' +
            '<h3></h3><div class="retro-body"></div><p role="status" aria-live="polite"></p>' +
            '<div class="retro-commands"></div></div></div>', false, retroIcon);
        surface.retro = true;
        const { node } = surface;
        node.classList.add('is-signin','is-retro');
        const aside = node.querySelector('aside');
        const heading = node.querySelector('h3');
        const body = node.querySelector('.retro-body');
        const commands = node.querySelector('.retro-commands');
        const feedback = node.querySelector('[role=status]');
        const cover = document.querySelector('.nav-editor-cover:not([hidden])');
        if (cover?.src) {
            const art = new Image();
            art.alt = '';
            art.className = 'social-game-backdrop';
            art.src = cover.src;
            node.prepend(art);
        }

        let screen, username = '', expires = 0, code = '', account, timer, justLinked = false, local = !socialEnabled;
        const errors = {
            retro_invalid_username: 'Confira o nome de usuário e tente novamente.',
            retro_player_not_found: 'Perfil não encontrado. Confira o nome de usuário.',
            retro_user_not_found: 'Perfil não encontrado. Volte e confira o nome de usuário.',
            retro_clipboard: 'Copie a Web API Key no site oficial e selecione Colar chave.',
            retro_invalid_key: 'Chave inválida. Copie a Web API Key atual e tente novamente.',
            retro_motto_mismatch: 'Código não encontrado no lema. Salve a alteração no site e confirme novamente.',
            retro_not_configured: 'Integração indisponível no servidor. Tente novamente mais tarde.',
            retro_rate_limited: 'Muitas tentativas. Aguarde um momento e tente novamente.',
            invalid_state: 'O código perdeu a validade. Gere outro para continuar.',
            account_already_linked: 'Este perfil já está vinculado a outra conta do Doorpi Social.',
            provider_already_connected: 'Já existe uma conta vinculada. Atualize para consultá-la.',
            busy: 'Há outra sincronização em andamento. Aguarde e tente novamente.',
            interrupted: 'A conexão foi interrompida. Tente novamente.',
            unconfigured: 'Endereço do Doorpi Social indisponível. Verifique a configuração.'
        };
        const message = text => { feedback.textContent = text || ''; };
        const post = (op, args = {}) => send('retroAccount', { op, request: surface.request, ...args });
        function request(op, notice, args) {
            if (surface.busy) return;
            surface.request = next();
            surface.busy = true;
            commands.setAttribute('aria-busy', 'true');
            message(notice);
            post(op,args);
        }
        function button(action, label, activate, primary = false) {
            const b = document.createElement('button');
            b.type = 'button';
            b.dataset.retro = action;
            b.textContent = label;
            if (primary) b.className = 'doorpi-social-primary';
            b.onclick = () => { if (!surface.busy || action === 'back') activate(); };
            commands.append(b);
            return b;
        }
        function setup(state, title, text) {
            screen = state;
            clearInterval(timer);
            heading.textContent = title;
            body.textContent = text;
            commands.replaceChildren();
            message('');
            aside.innerHTML = '<div class="retro-brand">' + retroIcon + '<span>Retro<span>Achievements</span></span></div>';
        }
        const backButton = () => button('back','Voltar',surface.goBack);
        function showPanelQr() {
            // This static code opens the official account panel without personal data.
            aside.innerHTML = '<img class="retro-qr" alt="" src="native-assets/retro-control-panel.svg"><span>retroachievements.org</span>';
        }
        function login() {
            local = true;
            if (!socialEnabled) { identify(); return; }
            setup('login','Vincular conta','Use o Doorpi Social ou vincule apenas neste console com a sua chave do RetroAchievements.');
            focus(button('login','Entrar no Doorpi Social', show,true));
            button('local','Vincular neste console',() => identify());
            backButton();
        }
        function key() {
            setup('key','Chave de acesso','O QR abre o painel no celular. Neste computador, abra o site e copie a Web API Key em Keys. Selecione Colar chave. Ela fica protegida neste perfil do Windows.');
            showPanelQr();
            focus(button('paste','Colar chave',() => request('paste','Consultando o perfil…',{ username }),true));
            button('browser','Abrir site no navegador',() => post('browser'));
            backButton();
        }
        function identify(notice, restore) {
            setup('name',local ? 'Vincular neste console' : 'Vincular conta',local
                ? 'Informe seu usuário do RetroAchievements. Use o QR para consultar seu perfil. Na próxima etapa, copie a chave de acesso no computador.'
                : 'Informe seu usuário do RetroAchievements. O QR abre o painel oficial para confirmar a conta pelo lema.');
            showPanelQr();
            const form = document.createElement('form');
            form.innerHTML = '<label>Nome de usuário<input autocomplete="off" autocapitalize="none" spellcheck="false" maxlength="32" required></label>';
            const input = form.querySelector('input');
            input.value = username;
            body.append(form);
            const start = () => {
                username = input.value.trim();
                if (!username) { message('Informe seu nome de usuário.'); focus(input); return; }
                if (local) key();
                else request('start','Consultando o perfil…',{ username });
            };
            form.onsubmit = e => { e.preventDefault(); start(); };
            const submit = button('start','Continuar',start,true);
            if (!local) button('local','Usar chave neste console',() => {
                username = input.value.trim();
                local = true;
                identify();
            });
            backButton();
            message(notice);
            focus(restore ? submit : input);
        }
        function verify() {
            setup('code','Confirmar a conta de ' + username,'Leia o QR code ou abra o site. Substitua temporariamente o lema (Motto) pelo código abaixo, salve e confirme aqui.');
            showPanelQr();
            const value = document.createElement('strong');
            value.className = 'retro-code';
            value.textContent = code;
            const time = document.createElement('small');
            body.append(value,time);
            const submit = button('verify','Confirmar vínculo',() => {
                if (Date.now() >= expires) request('start','Gerando outro código…',{ username, code });
                else request('complete','Verificando o lema…',{ code });
            },true);
            button('copy','Copiar código',() => post('copy',{code}));
            button('browser','Abrir site no navegador',() => post('browser'));
            backButton();
            const tick = () => {
                const s = Math.max(0,Math.ceil((expires-Date.now())/1000));
                time.textContent = s ? 'Expira em ' + Math.floor(s/60) + ' min ' + String(s%60).padStart(2,'0') + ' s' : 'Código expirado';
                if (!s) {
                    submit.textContent = 'Gerar novo código';
                    clearInterval(timer);
                }
            };
            timer = setInterval(tick,1000);
            tick();
            focus(submit);
        }
        function confirmRemoval() {
            setup('remove','Desvincular conta?', (account.local ? 'A chave e as conquistas de ' + account.username + ' serão removidas deste perfil.' :
                'As conquistas de ' + account.username + ' sairão deste perfil e do Doorpi Social.') + ' O histórico no RetroAchievements será preservado.');
            focus(button('back','Cancelar',surface.goBack,true));
            button('remove','Desvincular',() => request('unlink','Desvinculando…'));
        }
        function connected(data, restore) {
            account = data;
            setup('connected',data.username,'');
            const summary = document.createElement('strong');
            summary.textContent = [data.games === 1 ? '1 jogo' : data.games + ' jogos',
                data.unlocked === 1 ? '1 conquista' : data.unlocked + ' conquistas',
                data.platinum === 1 ? '1 platina' : data.platinum + ' platinas'].join(' · ');
            body.append(summary);
            const note = document.createElement('p');
            note.textContent = justLinked ? 'Conta vinculada. Você já pode restaurar seu lema no site.' :
                'A platina considera apenas as conquistas oficiais do conjunto principal.';
            body.append(note);
            const sync = button('sync',data.syncing ? 'Verificar atualização' : 'Sincronizar agora',() =>
                request(data.syncing ? 'status' : 'sync','Atualizando conquistas…'),true);
            button('unlink','Desvincular conta',confirmRemoval);
            backButton();
            message(data.error === 'retro_invalid_key' ? 'Chave inválida. Desvincule a conta e vincule novamente com a chave atual.' :
                data.error ? errors[data.error] || 'Sem conexão. Exibindo a última sincronização.' :
                data.syncing ? 'Sincronizando conquistas. Você pode voltar ao perfil.' :
                data.issue === 'retro_partial' ? 'Importação parcial. Sincronize novamente para continuar.' :
                data.issue ? 'A atualização falhou. Tente sincronizar novamente.' :
                data.lastSync ? 'Última sincronização em ' + new Date(data.lastSync).toLocaleString('pt-BR') : '');
            focus([...commands.children].find(b => b.dataset.retro === restore) || sync);
        }
        surface.dispose = () => clearInterval(timer);
        surface.cancel = () => { if (surface.busy || code) post('cancel'); };
        surface.goBack = () => {
            if (!surface.busy && screen === 'code') {
                post('cancel');
                code = '';
                if (local) key(); else identify('', true);
                return;
            }
            if (!surface.busy && screen === 'key') { identify('', true); return; }
            if (!surface.busy && screen === 'remove') { connected(account,'unlink'); return; }
            close();
        };
        surface.reload = () => request('status','Consultando vínculo…');
        surface.receive = data => {
            if (data.profileId !== surface.profileId || data.profileId !== window._doorpiCurrentUserId) return;
            if (!data.request) {
                if (!surface.busy && screen === 'connected') {
                    if (data.linked) connected(data,document.activeElement?.dataset.retro);
                    else identify();
                }
                return;
            }
            if (data.request !== surface.request) return;
            if (data.type === 'retroAction') {
                message(data.ok ? (data.op === 'copy' ? 'Código copiado.' :
                    screen === 'key' ? 'Volte ao Doorpi após copiar a chave.' : 'Volte ao Doorpi depois de salvar o lema.') :
                    screen === 'key' ? 'Acesse retroachievements.org e abra o painel da conta.' : 'A ação falhou. Use o QR code e digite o código no site.');
                return;
            }
            surface.busy = false;
            commands.removeAttribute('aria-busy');
            if (data.error === 'login' || data.error === 'unconfigured') { login(); return; }
            if (data.error === 'retro_not_configured' && !data.linked) {
                local = true;
                identify('O servidor está indisponível. Use a chave neste console.');
                return;
            }
            if (data.error) {
                if (data.linked && screen !== 'remove') { connected(data); return; }
                if (data.error === 'invalid_state') { expires = 0; verify(); }
                if (screen === 'loading' || screen === 'login' || data.error === 'provider_already_connected') {
                    setup('error','Não foi possível consultar o vínculo','');
                    focus(button('retry','Tentar novamente',surface.reload,true));
                    backButton();
                }
                message(errors[data.error] || 'Confira a conexão e tente novamente.');
                return;
            }
            local = !!data.local || !socialEnabled;
            if (data.op === 'start' || data.op === 'paste') {
                username = data.username;
                code = data.code;
                expires = data.expires;
                verify();
            } else if (data.linked) {
                if (data.op === 'complete') { justLinked = true; code = ''; }
                connected(data);
            } else {
                justLinked = false;
                if (data.op === 'unlink') username = '';
                identify(data.op === 'unlink' ? 'Conta desvinculada.' : '');
            }
        };
        setup('loading','RetroAchievements','');
        focus(backButton());
        surface.reload();
    }
