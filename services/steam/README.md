# Vínculo da Steam no Doorpi

O serviço usa [OpenID da Steam](https://partner.steamgames.com/doc/features/auth) para identificar a conta. O navegador conversa com o site oficial. O Doorpi recebe uma sessão restrita a seis consultas da Web API da Steam. A senha é digitada somente no domínio da Steam.

## Modos de sincronização

O modo padrão usa o Worker e não pede uma chave ao jogador. A descoberta de jogos recentes ocorre a cada seis horas de uso, com nova consulta das conquistas quando há mudança de horas ou de atividade, ou após um dia. A revisão semanal da biblioteca verifica jogos novos e alterados. O cliente volta a conferir conquistas de jogos inativos após 28 dias na revisão automática. Os dados de raridade têm janela de sete dias para atualização quando o jogo volta a ser consultado.

O modo pessoal consulta os jogos recentes a cada duas horas. Os seis métodos de dados seguem diretamente para a Valve. A chave fica no SQLite do perfil, protegida por DPAPI do Windows. O código nativo lê a área de transferência somente após a ação explícita do jogador. Nenhuma chave pessoal é enviada ao Worker, à interface web, ao Drive ou ao Social. O vínculo de contas novas ainda exige a confirmação da identidade no navegador. Uma chave pessoal não comprova a propriedade de uma conta.

Quem já tinha uma chave com SteamID válido ou perfil previamente importado mantém o modo pessoal. A troca para o padrão preserva a chave protegida para reativação. Desvincular remove as credenciais deste perfil e preserva o histórico publicado. A validade de horas e troféus detectados pelo próprio Doorpi independe desses dois modos.

## Continuidade e cotas

Voltar, fechar o menu ou sair da página da Steam no Doorpi preserva a operação nativa. Fechar o navegador antes de concluir a autorização requer reabri-lo. Ao encerrar o aplicativo ou trocar de perfil, o último lote concluído fica no SQLite do usuário. A importação completa salva as pendências após a descoberta e a cada 20 jogos. Uma falha pode exigir nova consulta de jogos do último lote. Ao entrar novamente no perfil, o aplicativo agenda a retomada, respeitando a disponibilidade da rede, a atividade de jogo e o horário de nova tentativa. A última cópia publicada permanece disponível até a transação final.

O Worker conta somente chamadas que chegam à Valve. A partir de 1.000 por SteamID no dia UTC, orienta o cliente a reduzir o ritmo. Em 2.000, pausa até a virada do dia. Ao atingir 80% do orçamento global, o ritmo é reduzido para todos. Em 95%, a reserva atende contas com menos de 100 chamadas naquele dia. O limite global continua em 70.000. Trocar de sessão não renova a cota. O cliente pode aguardar a retomada automática ou mudar para uma chave pessoal, mantendo o lote da mesma conta.

## Operação

A pasta contém um Worker independente com Durable Object SQLite e dois limites por IP. Use uma conta Cloudflare com Workers e Durable Objects disponíveis. Execute os comandos nesta pasta com o Wrangler autenticado. O valor de `ORIGIN` em `wrangler.toml` precisa coincidir com o endereço HTTPS esperado pelo cliente, sem barra final.

```sh
node --test worker.test.mjs
npx wrangler deploy --dry-run
npx wrangler deploy
npx wrangler secret put STEAM_API_KEY
```

O último comando solicita a credencial sem incluí-la na linha de comando. O [cabeçalho oficial de autenticação](https://partner.steamgames.com/doc/webapi_overview/auth) é enviado exclusivamente para `api.steampowered.com`. A chave de serviço permanece em um secret do Worker. Preserve-a fora de commits, registros de diagnóstico e pacotes do desktop. Os testes usam Node 22.13 ou superior, SQLite em memória e respostas HTTP simuladas, sem uma conta Steam ou Cloudflare.

Em `GET /health`, HTTP 200 indica que o secret tem o formato esperado. HTTP 503 indica configuração incompleta. Para validar acesso ao provedor, conecte uma conta de teste no Doorpi e confira a identidade, a biblioteca, os detalhes dos troféus e o desvínculo.

## Contrato

As operações que recebem um corpo usam `application/json`. Os pedidos de início e consulta do vínculo não aceitam parâmetros na URL. IDs de vínculo, verificadores e tokens são sequências base64url sem preenchimento, com 43 caracteres e origem em 32 bytes.

1. O desktop gera um `verifier` aleatório. Envia `POST /v1/link/start` com `{ "challenge": "…" }` calculado por `base64url(SHA256(UTF8(verifier)))`. A resposta inclui `id` e `url`.
2. O desktop abre a URL HTTPS recebida no navegador padrão. O serviço define um cookie temporário por tentativa, redireciona à Steam e valida a [resposta OpenID](https://openid.net/specs/openid-authentication-2_0.html#verification) no retorno. Reabrir o mesmo link invalida o cookie anterior. Uma confirmação válida associa o SteamID ao vínculo por até dez minutos desde o início.
3. A cada três segundos, o desktop envia `POST /v1/link/poll` com `id` e `verifier`. A resposta 202 indica espera, 403 indica cancelamento e 410 significa vínculo indisponível ou vencido. A primeira consulta bem-sucedida recebe `steamId` e `token`. Somente o hash do token, o SteamID e a validade ficam na tabela de sessões.
4. O desktop usa `Authorization: Bearer <token>` nas consultas `GET /v1/steam/<interface>/<método>/<versão>` e em `POST /v1/disconnect`. O desvínculo revoga a sessão. A validade máxima é de 90 dias. O alarme do Durable Object remove estados vencidos em lotes a cada 30 minutos. A validade é conferida em cada consulta.

A lista de operações permitidas em `protocol.mjs` contém `GetPlayerSummaries`, `GetOwnedGames`, `GetRecentlyPlayedGames`, `GetPlayerAchievements`, `GetSchemaForGame` e `GetGlobalAchievementPercentagesForApp`. A consulta de biblioteca inclui os jogos gratuitos jogados e solicita licenças familiares. A visibilidade depende do que a [Steam disponibilizar para a conta](https://partner.steamgames.com/doc/webapi/IPlayerService). O serviço rejeita consultas a outros SteamIDs, métodos desconhecidos e parâmetros duplicados. Somente catálogos de conquistas e percentuais globais usam cache compartilhado, por até 24 horas.

Respostas 401 exigem novo login. Respostas 403 podem indicar privacidade. Erros 400 ou 404 na consulta de conquistas de um jogo indicam dados indisponíveis. Em 429, aguarde o intervalo de `Retry-After`. O Worker limita cada IP a 300 requisições e 10 novos vínculos por minuto por localidade, com orçamento global de 70.000 chamadas à Web API por dia UTC. A Valve estabelece uma [cota de 100.000 chamadas diárias](https://steamcommunity.com/dev/apiterms). Considere o uso de outros serviços que compartilhem a mesma chave.
