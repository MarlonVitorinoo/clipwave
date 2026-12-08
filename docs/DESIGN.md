# Design

Esqueleto do design system do Clipwave. Detalhes (componentes, estados, motion) virão depois.

## Direção

Tema escuro "neon tide": superfícies profundas, acento em gradiente ciano→violeta e coral reservado para gravação.

## Tokens

Fonte da verdade: `src/renderer/src/styles/tokens.css`.

| Token | Valor | Uso |
| --- | --- | --- |
| `--cw-bg` | `#08090F` | fundo do app |
| `--cw-surface` | `#0F1120` | cards e painéis |
| `--cw-surface-raised` | `#151830` | camadas elevadas |
| `--cw-text` | `#F2F3FA` | texto principal |
| `--cw-muted` | `#8B90AD` | texto secundário |
| `--cw-accent-cyan` | `#6EE7FF` | início do gradiente |
| `--cw-accent-violet` | `#8B5CF6` | fim do gradiente |
| `--cw-recording` | `#FF6B6B` | gravação / perigo |
| `--cw-radius-sm/md/lg` | `10/16/24px` | cantos |
| `--cw-shadow-glow` | glow violeta | destaque |

## Tipografia

- Display: Space Grotesk (wordmark, títulos).
- Texto: Inter (UI e corpo).
- Ambas via `@fontsource`, sem CDN.

## Princípios

1. Escuro por padrão, contraste confortável.
2. Acento com propósito: gradiente para identidade, coral só para gravar/parar.
3. Movimento discreto; UI não compete com o gameplay.
4. Acessibilidade: foco visível, alvos grandes, textos legíveis.

TODO: escala de espaçamento, componentes base (Button, Badge, Panel), estados de foco, motion tokens.
