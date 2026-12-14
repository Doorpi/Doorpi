# Integração com o Doorpi Social

O Doorpi Social está disponível apenas em **Debug**. Em **Release**, a opção aparece em **Conta e perfil → Sincronização** como **Em breve**, sem interação, e o host desativa login, vínculo, desvínculo e envio de histórico, inclusive com uma sessão salva ou uma URL configurada. Os vínculos locais são preservados. Google Drive, Steam e a revisão de jogos pelo IGDB permanecem disponíveis.

Em **Conta e perfil → Sincronização → Doorpi Social**, entre com e-mail e senha usando o teclado virtual ou físico. O Doorpi autentica em `POST /v1/auth/login`, pede um código em `POST /v1/connections/doorpi/start` e conclui em `POST /v1/connections/doorpi/complete`. Após a confirmação, a tela volta às configurações e o nome do vínculo fica salvo no SQLite. A sessão renovável do Social fica no SQLite local, criptografada com DPAPI para o usuário Windows, o perfil e o endereço da API. A senha e o código são transitórios. O Doorpi envia alterações no histórico local e no histórico recebido do Drive enquanto o aplicativo está em execução. A opção Desvincular remove a conexão no Social e a sessão local. Vínculos antigos ou criados por código precisam de um login para habilitar os envios automáticos. **Usar código de vínculo** oferece uma opção para quem já gerou um código no Social.

## Configuração da API

Em Debug, a variável de ambiente `DOORPI_SOCIAL_API_BASE` do processo tem precedência sobre a propriedade MSBuild de mesmo nome. Informe a base da API, incluindo um prefixo de caminho se necessário. Os endpoints de login e vínculo usam a mesma base.

| Configuração | Comportamento sem base informada |
| --- | --- |
| Debug | Usa `http://localhost:8080` |
| Release, inclusive com DoorpiLocalTest=true | Serviço desativado |

Use HTTPS para hosts remotos. HTTP é aceito para `localhost` e `127.0.0.1`. O cliente desativa redirecionamentos e cookies e espera até 20 segundos pela resposta.

## Identidade e horas

O Doorpi é uma fonte oficial de horas, troféus e platinas. A pessoa pode usar só o Doorpi. Uma conta Steam é opcional, inclusive para jogos locais que usam AppID como identificador de catálogo. O relógio da sessão, o catálogo e o registro local de desbloqueios funcionam independentemente da importação Steam.

Uma sessão fica vinculada ao perfil, à identidade local e ao destino de execução. A troca do nome de exibição não altera a origem dos dados. Para executáveis locais o Doorpi compara também o SHA-256 do arquivo no início da partida. Caminhos e hashes de executáveis ficam fora do envio ao Social. Um jogo sem identificação global preserva suas horas em `pending_games`. Assim, uma recompilação pode receber o ID do jogo de console sem que exista uma edição Steam.

O sistema usa o maior total de horas reconhecido para a mesma identidade. A conclusão exige o conjunto completo de conquistas e pode vir de outra fonte que a das horas. Duplicatas de uma mesma conquista no mesmo catálogo contam uma vez. O relógio do servidor limita crescimento após o primeiro envio. Um cliente sob controle da pessoa ainda pode falsificar a primeira importação ou alterar binários.

A abertura dos jogos segue o fluxo normal. O vínculo leva o histórico com as identificações disponíveis, incluindo entradas legadas sem AppID ou IGDB.

O cadastro de jogos sem AppID Steam consulta o IGDB independentemente da origem da capa, inclusive com arquivo local, SteamGridDB ou sem arte. Uma única correspondência exata é aceita automaticamente, considerando ano e plataforma quando disponíveis. Para jogos adicionados manualmente e ROMs, os casos incertos abrem a revisão. A escolha preserva a chave local, as artes já salvas e o tempo jogado.

**Jogos a identificar** permite retomar a revisão de jogos instalados mesmo antes da primeira partida e de entradas do histórico. A consulta exibe até seis candidatos. O envio ao Social inclui jogos com tempo registrado ou conquistas desbloqueadas, mesmo no primeiro minuto.
## Contrato para o Social

O snapshot v1 contém dois arrays com o mesmo formato de jogo.

- `games` contém as entradas com `steam_app_id` ou `igdb_id` positivo.
- `pending_games` contém horas registradas cujo jogo de catálogo ainda precisa ser identificado. Os dois IDs de catálogo são zero. O vínculo também funciona com `games: []`.

A chave de uma entrada é o par `(account_id, game_key)`. O Doorpi usa o ID local do jogo ou, quando só existe o histórico, a chave de biblioteca preservada ou o ID persistente daquele registro. Uma confirmação move a entrada para `games` no próximo envio com a mesma chave e o tempo total consolidado em segundos. Os totais são cumulativos. O limite conjunto é de 5.000 entradas e 2 MiB, com prioridade para os jogos identificados e, dentro de cada grupo, os mais recentes.

O Social armazena `pending_games` por conta e chave local. Em **Configurações → Jogos do Doorpi para identificar**, o usuário abre a avaliação do jogo local; o editor busca candidatos pelo nome no IGDB e pede confirmação. A escolha move as horas para o jogo canônico, grava o alias e não pergunta de novo. Até a confirmação, as horas ficam no jogo local e entram no peso da avaliação. Um novo snapshot da mesma chave atualiza o total sem desfazer a escolha.

Execute `dotnet run --project Doorpi.Social.Tests` para validar o contrato, a persistência e os resultados simulados da API. A suíte usa SQLite isolado e respostas HTTP locais em memória.

O perfil local de execução (Visual Studio e dotnet run) configura a API de desenvolvimento em http://localhost:8080. O site de desenvolvimento usa http://localhost:8090.

## RetroAchievements

Em **Conta e perfil → Sincronização → RetroAchievements**, o vínculo local funciona inclusive em Release, com o Doorpi Social desativado. É necessário acesso à internet para consultar a [Web API](https://api-docs.retroachievements.org/getting-started). A lista já sincronizada fica disponível offline.

1. Informe o usuário do RetroAchievements. No mesmo computador, abra o [painel oficial](https://retroachievements.org/controlpanel.php) e copie a **Web API Key** em **Keys**.
2. Selecione **Colar chave** no Doorpi. Só essa ação lê a área de transferência. O código nativo usa a chave para consultar o provedor. A interface WebView e o servidor do Doorpi não recebem essa chave.
3. Salve seu lema original. No painel aberto pelo navegador ou pelo QR, substitua temporariamente **Motto** pelo código gerado. Confirme no Doorpi em até dez minutos e restaure seu lema. O código serve para [confirmar o perfil](https://api-docs.retroachievements.org/connect/standalone), pois uma chave válida permite ler vários perfis.
4. O vínculo confirmado guarda o identificador estável do jogador e a chave protegida pelo Windows (DPAPI) em um documento do SQLite por perfil. A importação ocorre em lotes de até 12 jogos, com nova consulta ao entrar no perfil, ao terminar uma sessão ou em **Sincronizar agora**. O índice aceita até 5.000 registros. Dados válidos permanecem disponíveis em caso de falha. **Desvincular conta** remove do perfil o vínculo e sua coleção local.

### Regras dos troféus

O índice de progresso indica os jogos a consultar. A lista válida vem de [GetGameExtended](https://api-docs.retroachievements.org/v1/get-game-extended), com `f=3`, `ParentGameID` explicitamente nulo e contagem consistente. O cliente cruza os IDs com [GetGameInfoAndUserProgress](https://api-docs.retroachievements.org/v1/get-game-info-and-user-progress). Só há uma platina por conjunto principal completo. Maestria indica que todos os desbloqueios foram em Hardcore. Subconjuntos e itens não oficiais ficam fora.

O Doorpi classifica o percentual geral `100 × NumAwarded / NumDistinctPlayers` antes de arredondar. Ouro vai até 7%, prata até 20%, bronze até 50% e ferro acima de 50%. Dados ausentes ou inconsistentes deixam a conquista sem classificação. Os RetroPoints (`TrueRatio`) aparecem como contexto. O teste `dotnet run --project Doorpi.Steam.Tests` inclui exemplos de amostras de tamanhos distintos e a suíte `Doorpi.Social.Tests` confere o cliente com respostas simuladas.

### Conexão opcional pelo Social

O vínculo do servidor requer a migração `00027_retroachievements.sql` e uma chave própria em `RETROACHIEVEMENTS_API_KEY`. No desktop, o modo Social permanece restrito ao Debug. Com a sessão ativa, o usuário pode verificar o lema sem copiar sua chave. O vínculo exclusivamente local não alimenta automaticamente o catálogo do Social.

Para usar conquistas do servidor nas avaliações, a tabela `game_external_ids` precisa associar de forma inequívoca a fonte `retroachievements` e o identificador `ConsoleID:GameID` ao jogo. A coleção independe dessa associação. Horas e conclusão são selecionadas separadamente. Vale a maior duração validada e a conclusão mantém contagem, total e origem do mesmo conjunto.
