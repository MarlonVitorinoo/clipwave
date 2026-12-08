# Mockup · Clipwave

Mockup navegável do sistema visual **Midnight Wave** (S1–S6), em um único arquivo HTML.

## Como abrir

1. Dê dois cliques em `index.html` (ou abra no navegador com `Ctrl+O`).
2. Use os links do topo para pular entre as telas: Início, Biblioteca, Player e editor, Ajustes, Onboarding, Estados e toasts.

Não precisa de servidor, build, npm, internet ou qualquer dependência. O arquivo é self-contained: CSS inline, ícones SVG inline e nenhuma imagem externa.

## O que tem dentro

- **S1 · Início**: hero do replay buffer com dial, strip de métricas, clipes recentes e card de auto-clip.
- **S2 · Biblioteca**: filtros, busca no topbar, grid de clipes, hover overlay e menu de contexto.
- **S3 · Player e editor**: vídeo, transporte, timeline com alças de corte e painel de propriedades/ações.
- **S4 · Ajustes**: cards de captura, storage, atalhos, auto-clip, áudio, aparência e o bloco local-first.
- **S5 · Onboarding**: 3 passos com progresso, passo 2 ativo (tela, pasta e buffer).
- **S6 · Estados e toasts**: biblioteca vazia, busca sem resultado, toasts, editor sem clipe, tooltip e estados de botões/controles.

Tudo é PT-BR e plausível: jogos, títulos de clipes, durações e tamanhos são exemplos. Não há dados de conta, nuvem ou login — o produto é local-first.

## Notas

- Melhor visualização em janelas de 1280 px ou mais. O layout também responde abaixo disso (sidebar vira rail, grids empilham).
- O mockup usa `'Segoe UI', system-ui` para garantir abertura em qualquer Windows. A especificação de produção usa Space Grotesk (display) + Inter (texto), documentadas em `docs/DESIGN.md`.
- Hover, foco e âncoras funcionam; o restante é estático de propósito. Nenhum dado é salvo.

## Relacionado

- `docs/DESIGN.md` — princípios, tokens, componentes, telas, acessibilidade e o que não se copia do Medal.
