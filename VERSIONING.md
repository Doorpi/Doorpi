# Versionamento do Doorpi

Durante o beta, o Doorpi usa o formato:

```text
0.MUDANCA.CORRECAO
```

O primeiro componente permanece `0` enquanto o produto estiver em beta. A primeira versão estável será `1.0.0`.

## Componentes

- **`MUDANCA`** identifica uma geração de mudanças. Avança quando a release adiciona capacidade visível, altera comportamento ou dados, ou reúne um conjunto novo de recursos. Ao avançar, `CORRECAO` volta a `0`.
- **`CORRECAO`** identifica correções da mesma geração. Avança em correções de bug, desempenho, texto, layout e compatibilidade, sem introduzir capacidade nova.

Uma correção altera apenas `CORRECAO`. Uma grande mudança altera `MUDANCA` e zera `CORRECAO`. Não acumule correções de gerações diferentes no último componente.

## Exemplos

- `0.12.0`: RetroAchievements, vínculo com a Steam e reorganização de conta e perfil.
- `0.12.1`: primeira correção da geração `0.12`.
- `0.12.2`: correção seguinte, ainda da geração `0.12`.
- `0.13.0`: próxima grande mudança.
- `1.0.0`: saída do beta.

## Como classificar

- Nova integração, novo fluxo, nova tela ou mudança estrutural: `MUDANCA`. A integração com o IGDB, por exemplo, foi uma grande mudança.
- Ajuste no comportamento que já existe, mesmo quando melhora bastante o resultado (formato de pesquisa, layout, textos, ordem): `CORRECAO`.
- Correção sem nova capacidade: `CORRECAO`.
- Refatoração interna sem mudança de comportamento: pode entrar em uma correção ou não gerar release.
- Alteração apenas de documentação ou testes: não exige release.

Na dúvida, pergunte se o usuário precisa saber ou fazer algo diferente. Se sim, é uma grande mudança. Se não, é uma correção.

A área tocada não define a classificação: mexer na pesquisa do IGDB é uma correção, enquanto integrar o IGDB foi uma grande mudança.

## Regras de release

- A versão é comunicação, não contrato técnico. Compatibilidade de armazenamento e atualização continuam no manifesto, no `minUpdaterVersion` e no schema.
- A tag do GitHub usa `vX.Y.Z` e o instalador publicado usa `01-DoorpiSetup.exe`.
- As notas seguem o formato publicado, em pt-BR e inglês, com 3 a 5 itens curtos.
- Uma versão só é considerada publicada depois que os pacotes, as assinaturas e o manifesto foram verificados.
