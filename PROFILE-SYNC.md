# Sincronização do perfil: Google Drive como login e banco do usuário

Este documento é a regra geral para qualquer IA ou pessoa que alterar dados do Doorpi.
Leia antes de mover, apagar ou "proteger melhor" qualquer informação do perfil.

## O modelo

A integração com o Google Drive se comporta como um **login SSO convencional**:

1. A pessoa entra com a conta Google no computador.
2. O Drive vira o **"mini banco" dos dados do usuário**: o mesmo `appDataFolder`
   privado do aplicativo é reaberto em qualquer máquina autenticada.
3. O perfil é o mesmo em qualquer PC. Trocar de computador não pode perder
   histórico, conquistas, controles, vínculos nem credenciais.

A conta Google é a fronteira de confiança. O `appDataFolder` é privado ao
aplicativo daquela conta, mas **não é criptografia ponta a ponta**: o Google e
quem tiver acesso à conta (ou a um token OAuth válido) pode ler o conteúdo.
Se um dia houver E2E, ele entra por cima deste contrato, com um segredo
portátil (senha ou código de recuperação); nunca quebrando o fluxo de login.

## A regra

**Tudo o que é dado do perfil sincroniza. Só a biblioteca local fica local.**

Fica local, por ser da máquina e não do perfil:

- jogos instalados, ROMs, emuladores, executáveis e caminhos locais;
- caches reconstruíveis (capas, catálogos de loja, índices);
- o token OAuth do Google (ele é o próprio login, um por dispositivo);
- cookies/sessões do WebView2 (lojas web pedem login de novo);
- envelopes DPAPI.

Todo o resto é perfil e precisa chegar do outro lado: histórico de jogos e
mídia, horas, conquistas, troféus, catálogos, controles e atribuições,
apresentação do perfil, jogos pendentes de identificação, vínculos com lojas e
**as credenciais desses vínculos** (RetroAchievements, Steam, Doorpi Social).

## Credenciais

Guardar a credencial apenas no DPAPI local é incompatível com o modelo acima.
DPAPI protege em repouso para aquele usuário do Windows; ele não é portátil.
O envelope DPAPI nunca é sincronizado, porque outra máquina não o decifra.

O que sincroniza é o **segredo bruto** dentro do cofre `doorpi-credentials.json`
no Drive. Cada máquina o re-protege com o DPAPI dela, usando a entropia local
(caminho do perfil, dono e base da API), e também mantém as cópias locais do
cofre (`credential-vault.json`, `credential-vault-base.json` e
`credential-conflicts/*.json`) dentro do `Doorpi.Storage` (SQLite) protegidas
em repouso com DPAPI (`CredentialVaultLocalProtection`). Nunca grave segredos
em texto puro no SQLite nem crie arquivos `.json` físicos fora do SQLite.

Invariantes do cofre:

1. **Chave por identidade estável**: `(provider, accountId, kind)`, por exemplo
   RetroAchievements + ULID, Steam + SteamID64, Doorpi Social + ConnectionId.
   Nunca use caminho local ou nome de usuário como chave.
2. **Tombstone explícito ao desvincular**. Ausência não é remoção. Sem isso,
   outra máquina ressuscita a credencial apagada.
3. **Merge por entrada**, com ancestral comum. Nunca substitua o cofre inteiro
   pelo estado local: uma instalação nova começa vazia e isso não significa
   "apagar tudo".
4. **Nunca trate arquivo ilegível como ausência**. Corrompido ou protegido por
   outro usuário do Windows interrompe a sincronização e preserva o cofre.
5. **Local-first e durável**: grava localmente no `Doorpi.Storage` (SQLite +
   DPAPI) antes mesmo da rede, só avança a base depois do ack remoto, valida a
   revisão e geração da sessão depois de cada `await` e mantém a base antiga
   quando a aplicação falhar. Em `401` de refresh rotacionado (Doorpi Social)
   ou sessão expirada, consulte o cofre remoto antes de invalidar o vínculo,
   evitando que um token antigo derrube outra máquina que já o renovou.
6. **Conflito e duplicatas no Drive não somem**: a versão perdedora vai para
   `credential-conflicts/` (protegida por DPAPI no SQLite), e eventuais arquivos
   `doorpi-credentials.json` irmãos criados em corrida no `appDataFolder` são
   mesclados antes de consolidar e limpar duplicatas.
7. **Segredo nunca em log**, mensagem de erro, telemetria ou interface.
8. **A coleção é cache**. Depois de aplicar a chave, consulte o provedor de
   novo; não sincronize a coleção pronta.

## Onde está

- `Doorpi/ProfileSync/CredentialVault.cs` — modelo, validação, merge por
  entrada, tombstones e laço remoto testável.
- `Doorpi/MainWindow.CredentialSync.cs` — agendamento, estado local e
  orquestração com o Drive.
- `Doorpi/MainWindow.CredentialSources.cs` — captura e aplicação de
  RetroAchievements, Steam e Doorpi Social.
- `Doorpi/ProfileSync/GoogleDriveSyncService.cs` — transporte do cofre no
  `appDataFolder`.

Validação: `dotnet run --project Doorpi.ProfileSync.Tests` cobre merge,
tombstones, corrida de escrita, fuzz de documento corrompido e estresse de
réplicas. `Doorpi.Steam.Tests` e `Doorpi.Social.Tests` cobrem os vínculos.
