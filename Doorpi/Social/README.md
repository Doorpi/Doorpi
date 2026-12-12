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

A abertura dos jogos segue o fluxo normal. O vínculo leva o histórico com as identificações disponíveis, incluindo entradas legadas sem AppID ou IGDB.

O cadastro de jogos sem AppID Steam consulta o IGDB independentemente da origem da capa, inclusive com arquivo local, SteamGridDB ou sem arte. Uma única correspondência exata é aceita automaticamente, considerando ano e plataforma quando disponíveis. Para jogos adicionados manualmente e ROMs, os casos incertos abrem a revisão. A escolha preserva a chave local, as artes já salvas e o tempo jogado.

**Jogos a identificar** permite retomar a revisão de jogos instalados mesmo antes da primeira partida e de entradas do histórico. A consulta exibe até quatro candidatos com o ID IGDB. O envio ao Social considera apenas jogos com tempo registrado e usa o AppID quando disponível.
## Contrato para o Social

O snapshot v1 contém dois arrays com o mesmo formato de jogo.

- `games` contém as entradas com `steam_app_id` ou `igdb_id` positivo.
- `pending_games` contém horas registradas cujo jogo de catálogo ainda precisa ser identificado. Os dois IDs de catálogo são zero. O vínculo também funciona com `games: []`.

A chave de uma entrada é o par `(account_id, game_key)`. O Doorpi usa o ID local do jogo ou, quando só existe o histórico, a chave de biblioteca preservada ou o ID persistente daquele registro. Uma confirmação move a entrada para `games` no próximo envio com a mesma chave e o tempo total consolidado em segundos. Os totais são cumulativos. O limite conjunto é de 5.000 entradas e 2 MiB, com prioridade para os jogos identificados e, dentro de cada grupo, os mais recentes.

O Social armazena `pending_games` por conta e chave local. Em **Configurações → Jogos do Doorpi para identificar**, o usuário abre a avaliação do jogo local; o editor busca candidatos pelo nome no IGDB e pede confirmação. A escolha move as horas para o jogo canônico, grava o alias e não pergunta de novo. Até a confirmação, as horas ficam no jogo local e entram no peso da avaliação. Um novo snapshot da mesma chave atualiza o total sem desfazer a escolha.

Execute `dotnet run --project Doorpi.Social.Tests` para validar o contrato, a persistência e os resultados simulados da API. A suíte usa SQLite isolado e respostas HTTP locais em memória.

O perfil local de execução (Visual Studio e dotnet run) configura a API de desenvolvimento em http://localhost:8080. O site de desenvolvimento usa http://localhost:8090.
