# Serviço de imagens do Doorpi

Debug usa https://doorpi-artwork-staging.dev-vicentini.workers.dev e Release usa https://doorpi-artwork.dev-vicentini.workers.dev. O cliente consulta GET /v1/games?q= e baixa as imagens diretamente de images.igdb.com. Apenas o título pesquisado é enviado ao serviço.

Para desenvolver localmente, use Node 22 na pasta deste arquivo. Copie .dev.vars.example para .dev.vars e configure as duas credenciais Twitch. Execute `node --env-file=.dev.vars dev.mjs`. Inicie o Doorpi com DOORPI_ARTWORK_SERVICE_URL=http://127.0.0.1:8787. Esse modo mantém o cache em memória.

Cada ambiente hospedado tem um Worker, um Durable Object SQLite e secrets próprios. O objeto reutiliza o token Twitch, limita o ritmo das buscas e guarda até 8192 entradas. Resultados positivos expiram em 24 horas e vazios em 15 minutos. Há limite por IP de 90 chamadas por minuto. A API pública aceita apenas pesquisas de jogos.

Com o Wrangler autenticado, publique homologação com `wrangler deploy --secrets-file .dev.vars` e produção com `wrangler deploy --env production --secrets-file .dev.vars`. Verifique a consulta antes de promover. O plano gratuito tem cotas diárias de requisições, duração e armazenamento. Para distribuição comercial, consulte a parceria do IGDB em https://api-docs.igdb.com/#partnership.

## Fundo automático de jogos

A consulta de jogos inclui as dimensões das artes e capturas. O campo opcional `background` traz `imageId`, `width` e `height` da imagem horizontal com maior resolução útil em 16∶9, considerando o limite de 3840 × 2160 do download automático. Em empate, a arte tem prioridade. A ordem de `landscapes` continua disponível para a galeria manual e para clientes anteriores.

O cliente respeita a preferência pelo SteamGridDB e os fundos já selecionados. Ao preencher um fundo vazio pelo IGDB, baixa apenas a versão escolhida. Para imagens acima de 1080p, a primeira tentativa recebe até 2,1 s. Em caso de falha, a versão de 1080p usa o tempo restante do limite de 3,5 s do fundo. Esse limite não inclui a consulta ao catálogo nem as outras etapas da importação.

Execute `node --test services/artwork/background.test.mjs` na raiz do projeto para verificar a classificação, a compatibilidade da galeria e o cache. A nova seleção requer o Worker e o cliente atualizados. Respostas antigas continuam usando o primeiro item de `landscapes` em 1080p.
