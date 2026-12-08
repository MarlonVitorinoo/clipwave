# Design · Clipwave

Direção visual **Midnight Wave**: uma sala escura de madrugada, iluminada pelo brilho do clipe. O app é local-first, nativo em WPF, e a interface existe para servir o gameplay: ela aparece quando você precisa, some quando o jogo está em foco e nunca compete com o momento.

Este documento é a especificação-alvo. O mockup navegável das telas está em [`docs/design/mockup/index.html`](design/mockup/index.html). A migração de `src/Clipwave.App/Themes/Tokens.xaml` para estes tokens é uma tarefa de implementação separada.

---

## 1. Direção e princípios

O Clipwave é uma onda que vira clipe. A marca combina um traço de áudio (a onda) com um quadro arredondado (o clipe). A UI traduz isso em três gestos: **sinal** (formas de onda, medidores, pulso de gravação), **profundidade** (camadas de superfície quase pretas, não vidro) e **contenção** (pouco glow, muita hierarquia).

**Princípios**

1. **O momento é o herói.** A tela inicial começa pelo buffer, não por métricas. O clipe recente aparece logo depois.
2. **Uma voz de ação.** Violeta → magenta é a voz de identidade e de ação primária. Ciano é dado, estado e "isto está vivo". Coral é só gravação, perigo e erro.
3. **Local-first é visível, não marketing.** "Sem conta" e "fica no seu PC" aparecem no rail, nos ajustes e no compartilhamento.
4. **Escuro com profundidade, não com glow.** A hierarquia vem de superfície, borda e espaço. Glow é exceção e responde a ação.
5. **Premium é contenção.** Tipografia apertada, padding generoso, controles desenhados à mão, zero emoji como ícone.
6. **Movimento responde.** Nada se move sozinho por decoração, exceto o pulso de REC e o equalizador do buffer, que são estado ao vivo.

**Marca**

- Símbolo: quadrado arredondado (raio 9/32) com gradiente violeta → magenta e uma onda de 3 cristas em branco.
- Wordmark: `clipwave` em caixa baixa, Space Grotesk 600, tracking −0.035em.
- Área de respiro: 12 px ao redor do símbolo; tamanho mínimo 24 px.
- Não esticar, não trocar as cores, não colocar a marca sobre thumbnail de jogo sem um scrim escuro.

---

## 2. Tokens

### 2.1 Cores

**Base e superfícies**

| Token | Hex | Uso |
| --- | --- | --- |
| `Bg` | `#0B0A10` | Fundo da janela e do conteúdo |
| `Surface` | `#13111B` | Cards, painéis, listas |
| `Elevated` | `#1A1726` | Cards elevados, item ativo, menus |
| `Elevated2` | `#211C30` | Estado hover de item ativo, segmented ativo |
| `Border` | `#262138` | Bordas de 1 px e divisores |
| `BorderStrong` | `#332B4A` | Bordas de controles e drop zones |
| `Overlay` | `rgba(8,7,12,.72)` | Badges sobre thumbnail, scrim de menu |

**Texto**

| Token | Hex | Uso |
| --- | --- | --- |
| `Text` | `#F4F1FA` | Títulos e texto principal |
| `Muted` | `#A9A2BE` | Corpo secundário, labels |
| `Meta` | `#8B84A3` | Metadados, legendas, placeholders |

**Acentos**

| Token | Hex | Uso |
| --- | --- | --- |
| `Violet` | `#8B5CF6` | Identidade, ícones ativos, bordas de seleção |
| `VioletSoft` | `#A78BFA` | Texto pequeno em violeta, links |
| `VioletDeep` | `#7C3AED` | Início do gradiente de ação |
| `Magenta` | `#F45C9A` | Fim do gradiente, favoritos, playhead |
| `MagentaDeep` | `#C93D7E` | Fim do gradiente de ação |
| `Cyan` | `#5EEAD4` | Dado, status, nível de áudio, sucesso |
| `Coral` | `#FF6B6B` | REC, perigo, erro |

**Gradientes**

| Token | Valor | Uso |
| --- | --- | --- |
| `ActionGradient` | `135deg, #7C3AED 0%, #A843A9 52%, #C93D7E 100%` | Botão primário, toggle on, barra de progresso |
| `BrandGradient` | `135deg, #8B5CF6 0%, #C84B9B 55%, #F45C9A 100%` | Marca, anel do buffer, indicador lateral |
| `WaveGradient` | `90deg, #5EEAD4 0%, #8B5CF6 50%, #F45C9A 100%` | Waveform, linha de áudio, detalhe de identidade |

**Fundos de estado**

| Token | Valor | Uso |
| --- | --- | --- |
| `VioletWash` | `rgba(139,92,246,.15)` | Chip ativo, nav ativo |
| `CyanWash` | `rgba(94,234,212,.05)` | Nota local-first, status buffer |
| `CoralWash` | `rgba(255,107,107,.075)` | Pill REC, botão destrutivo |
| `CoralBorder` | `rgba(255,107,107,.22)` | Borda do pill REC |
| `VioletGlow` | `rgba(139,92,246,.35)` | Sombra de hover/foco |

**Regras de uso**

- Violeta puro `#8B5CF6` tem contraste 4,4:1 sobre `Surface`: use em ícones, bordas e formas grandes, **nunca em texto pequeno**. Para texto, use `VioletSoft` (6,9:1).
- Ciano nunca é cor de CTA. Coral nunca é cor decorativa.
- Nada de arco-íris: a paleta tem três temperaturas (violeta, magenta, ciano) e um alerta (coral).
- Preto puro `#000000` é proibido em superfícies.

### 2.2 Tipografia

**Famílias**

| Papel | Fonte | Fallback |
| --- | --- | --- |
| Display / títulos | Space Grotesk | Segoe UI Variable Display, Segoe UI |
| Texto / UI | Inter | Segoe UI Variable Text, Segoe UI |
| Números técnicos | Cascadia Code | Consolas |

As duas famílias são OFL e devem ser embarcadas localmente no app (sem CDN, coerente com local-first). O mockup usa `'Segoe UI', system-ui` porque as fontes podem não estar instaladas na máquina de quem abre o HTML.

**Escala**

| Token | Tamanho / linha | Peso | Uso |
| --- | --- | --- | --- |
| `Caption` | 11 / 1.45 | 500 | Metadados de card, legendas, rodapés |
| `Small` | 12 / 1.5 | 400–500 | Chips, texto de botão, corpo pequeno |
| `Body` | 13 / 1.5 | 400–600 | Corpo padrão, botões, nav |
| `BodyLg` | 15 / 1.4 | 500–600 | Título de topbar, texto de destaque |
| `H3` | 17 / 1.25 | 600 | Título de card, seção de painel |
| `H2` | 22 / 1.15 | 600 | Título de página |
| `H1` | 32 / 1.06 | 600 | Hero, onboarding |
| `Display` | 44 / 1.02 | 600 | Momento de marca (onboarding) |
| `Mono` | 9.5–10 / 1.4 | 500 | Timecodes, duração, caminhos |

**Regras**

- Sentence case em tudo. Caixa alta só em `REC`, chips de jogo e keycaps.
- Tracking negativo apenas em títulos: −0.02 a −0.035em. Corpo em 0.
- Números em timecodes usam `tabular-nums` e fonte mono.
- Linha de texto ≤ 72 caracteres em descrições e documentos.
- Peso máximo 700, e só em wordmark e números de thumbnail.
- A escala principal começa em 11. Abaixo dela existe só o nível **Micro** (9–10,5), reservado a timecodes, badges sobre thumbnail, ticks de régua e hints de teclado; nunca para texto de leitura.

### 2.3 Espaçamento

Escala: **4, 8, 12, 16, 24, 32**. Layout pode usar 48 e 64.

- Padding de conteúdo: 28 px (20 px em janela estreita).
- Padding de card: 16–24 px.
- Gap entre cards: 14–16 px.
- Gap entre seções: 22–24 px.
- Entre label e valor: 4–6 px.
- Entre ícone e texto em botão: 7 px.

### 2.4 Raios

| Token | Valor | Uso |
| --- | --- | --- |
| `R6` | 6 | Badge, tooltip, keycap |
| `R8` | 8 | Chip, segmented, botão pequeno |
| `R10` | 10 | Botão, input, item de nav |
| `R12` | 12 | Thumbnail, painel interno, toast |
| `R14` | 14 | Clip card, storage card |
| `R16` | 16 | Card de seção, painel do editor |
| `R18` | 18 | Card principal |
| `R20` | 20 | Hero |
| `R22` | 22 | Janela do app |
| `Pill` | 999 | Chips, toggles, pills de status |

### 2.5 Sombras e elevação

| Nível | Valor | Uso |
| --- | --- | --- |
| Hairline | `inset 0 1px 0 rgba(255,255,255,.035)` | Todo card e controle elevado |
| E1 card | `0 18px 42px -30px rgba(0,0,0,.95)` | Cards em repouso |
| E2 hover | `0 20px 44px -28px rgba(139,92,246,.65)` | Hover de clip card |
| E3 popover | `0 26px 60px -14px rgba(0,0,0,.92)` | Menu, tooltip, toast |
| Window | `0 40px 120px -40px rgba(0,0,0,.95), 0 0 90px -40px rgba(139,92,246,.45)` | Janela sobre o desktop |
| Action glow | `0 10px 26px -12px rgba(139,92,246,.70)` | Botão primário |
| REC glow | `0 0 24px -4px rgba(255,107,107,.45)` | Pill REC |

Profundidade vem de **superfície + borda + hairline**. Blur/gauss só em popover e no hero; nunca em superfícies grandes.

### 2.6 Movimento

| Duração | Uso |
| --- | --- |
| 120 ms | Hover, press de botão, mudança de cor |
| 160 ms | Toggle, chip, foco, slider |
| 200 ms | Menu, toast, overlay, abertura de painel |
| 1.2 s loop | Equalizador do buffer |
| 1.8 s loop | Pulso do REC |

Easing: `cubic-bezier(.2,.8,.2,1)` (ease-out). Pressed encolhe para `scale(.98)`; menus entram com `translateY(-3px) + fade`; toasts sobem 8 px.

Nunca: bounce, parallax, transições acima de 240 ms, animação em texto de corpo. Respeitar a preferência do Windows por reduzir animações: loops param, fades caem para 0 ms.

---

## 3. Layout e shell

```text
┌──────────────────────────────────────────────────────────────┐
│ ┌──────────────┐ ┌─────────────────────────────────────────┐ │
│ │  marca 30px  │ │ topbar 64px: título · busca · REC · win  │ │
│ │              │ ├─────────────────────────────────────────┤ │
│ │  nav (5)     │ │                                         │ │
│ │              │ │  conteúdo: padding 28                   │ │
│ │              │ │                                         │ │
│ │  storage     │ │                                         │ │
│ │  local-first │ │                                         │ │
│ └──────────────┘ └─────────────────────────────────────────┘ │
└──────────────────────────────────────────────────────────────┘
      236 px
```

- Janela: 1280×820 padrão; mínimo 1040×640.
- Sidebar fixa de 236 px. Abaixo de 1120 px de largura, colapsa para rail de 76 px (só ícones).
- Topbar contextual de 64 px, com busca global, pill de captura e controles de janela.
- Conteúdo com padding 28 px e largura máxima de 1200 px.
- Biblioteca: 4 colunas acima de 1280 px; 3 colunas de 1040–1279.
- Editor: coluna de vídeo + painel de 326 px; abaixo de 1180 px o painel vira seção inferior.
- Ajustes: 2 colunas acima de 1180 px; 1 coluna abaixo.

---

## 4. Componentes

### 4.1 Botões

| Variante | Anatomia | Estados |
| --- | --- | --- |
| Primário | 34 px (sm 29, lg 40); raio 10/8/12; padding 14; Inter 12/600; `ActionGradient`; ícone 14 | Hover: `brightness(1.08)`. Pressed: `scale(.98)` + `brightness(.94)`. Focus: anel 2 px `VioletSoft` offset 2. Disabled: 40% de opacidade, sem sombra. |
| Ghost | Fundo `rgba(255,255,255,.022)`; borda `BorderStrong`; texto `Text` | Hover: fundo 5,5%, borda `#453A63`. Pressed: `scale(.98)`. Focus/disabled iguais. |
| Destrutivo | Fundo coral 9%; borda coral 28%; texto `#FF9C9C` | Hover: fundo 14%, borda 42%. Focus igual. |
| Ícone | Círculo 30 px; ícone 15 | Hover: fundo branco 6%. Borda opcional `Border`. Focus ring. |
| Link | Texto `VioletSoft` 11,5/500 | Hover `#C9B6FF`, sublinhado opcional. |

Sem cantos "pill" em botões de ação: pill é para chips, status e toggles.

### 4.2 Controles

| Componente | Especificação | Estados / regras |
| --- | --- | --- |
| Toggle (switch) | Trilho 36×20; thumb 14; inset 2 | Off: `#2A2438` + borda `#372F4C`. On: gradiente de ação + glow 14 px. Focus: anel no trilho. Disabled: 40%. Label 12 px. |
| Slider | Trilho 4 px; preenchimento violeta; thumb 14 branco com anel violeta 3 px | Hover: halo 5 px. Active: thumb `scale(.94)`. Teclado: ←/→ 1%, Shift 10%. Valor em mono 9,5. |
| Chip | 28 px (sm 24); raio pill; borda `Border`; texto 11 | Ativo: fundo violeta 15%, borda 42%, texto `#DCCEFF`. Contador mono 9 em pílula própria. Hover: branco 4,5%. |
| Segmented | Trilho 2 px; botões 24 px; raio 8 | Ativo: `Elevated2` + hairline. Hover: texto branco. Versão texto: padding 9. |
| Search | 34 px; raio 10; borda `Border`; ícone 15; placeholder `Meta`; `kbd` 9 mono | Focus: borda violeta 55% + halo 3 px. |
| Select | 27–29 px; raio 8; texto 10,5–12; chevron 11 | Hover: borda `BorderStrong`. Aberto: superfície `Elevated2`. |
| Keycap | 21 px; mono 9,5; borda 1 (2 na base) | Agrupado com separador `+` em `Meta`. |
| Range de timeline | Ver 4.5. | |

### 4.3 Superfícies

| Componente | Anatomia | Regras |
| --- | --- | --- |
| Card | Gradiente `Surface → Elevated` 60%, borda 1 px, raio 16–18, hairline | Sem hover em card estático. Sombra E1. |
| Hero | Raio 20; padding 26; gradientes radiais violeta/magenta; onda decorativa; grid 1fr + 286 | É a única superfície com glow ambiente. Dial de 188 px com anel cônico e ticks. |
| Stat strip | Grid 4; divisores de 1 px; ícone 29; valor 21 display | Menos "card", mais instrumento. Nota de tendência em ciano 8,5. |
| Clip card | Thumbnail 16:9 (raio 12 no topo), info 9/11; título 12/600 | Hover: borda violeta 42%, lift 1 px, overlay, play 40 px. Focus ring no card inteiro. Menu de contexto 192 px. |
| Thumbnail | Arte abstrata por jogo (gradiente + marca d'água tipográfica + scanline) | Badge de trigger no topo esquerdo; duração no canto inferior direito; favorito 22 px no topo direito; nome do jogo no inferior esquerdo. |
| Storage card | Raio 14; padding 12; medidor 5 px | Medidor com `BrandGradient`; valor 10,5; link de gestão. |

### 4.4 Feedback e status

| Componente | Especificação | Estados |
| --- | --- | --- |
| Pill REC | 26 px; coral 7,5% + borda 22%; dot 6 px; mono 9,5 para o tempo | Gravando: dot pulsando 1,8 s. Buffer: ciano, sem pulso. Pausado: neutro `Meta`, sem pulso. |
| Badge | 19 px; raio 6; fundo overlay 72%; borda branca 9%; texto 9/600 | Variantes: áudio (dot ciano), evento (dot violeta), manual (dot meta), duração (mono). |
| Toast | 340 px máx.; raio 12; ícone 24; título 10,5; descrição 9; progresso 2 px | Sucesso ciano, info violeta, erro coral. Empilha até 3; pausa no hover; fecha com X ou Esc; entra em 200 ms. |
| Tooltip | 9/500; fundo `#241E33`; borda `#3A3150`; raio 6; padding 5/8 | Aparece em 400 ms; some em 120 ms; nunca contém ação. |
| Empty state | Ilustração 96 px (anéis + ícone), título 16, corpo 10,5, ações | Sempre oferece uma saída: abrir captura, limpar filtros, abrir biblioteca. |
| Meter | Trilho 5 px `#241E33`; preenchimento gradiente | Sempre acompanhado de valor numérico. |

### 4.5 Player, timeline e painel do editor

- Vídeo 16:9, raio 16, com badges de resolução/trigger, play central de 52 px e timecode mono no canto.
- Transporte: 44 px; play 29, skip 27, volume slider 62 px, velocidade, tela cheia.
- Ruler: mono 8; 9 marcas de tempo.
- Waveform: 78 px; barras finas 2 px por gradiente mascarado, envelope recortado; região de corte violeta 10% + borda 65%, fora dela scrim 56%.
- Alças: 9 px, gradiente violeta, grip listrado; alvo de 24 px (padding invisível).
- Playhead: 1 px magenta + triângulo de 3,5 px, glow 8 px.
- Readout: três blocos (entrada/saída/corte) mono 10; ação primária fora da timeline.
- Painel: 326 px; título 17; chips 9; ações empilhadas; propriedades em linhas 10/9,5; bloco local-first ciano 4%; atalhos em keycaps 8.

### 4.6 Navegação e shell

- Sidebar: 236 px; padding 20/14/16; marca 30; nav 38 px, raio 10, ícone 17; ativo com gradiente violeta 20→4,5%, borda 24% e barra lateral de 3 px com glow; storage e nota local-first no rodapé.
- Topbar: título 14,5/600; busca 340 px; pill de captura; controles de janela 28 px (min/max/close, com close em coral no hover).
- Onboarding: painel de marca 392 px com arte de onda; progresso de 3 passos (22 px), conteúdo e footer fixo; sem sidebar.
- Ajustes: cards agrupados por assunto; campos em linhas com label + controle; nenhum "form gigante" sem hierarquia.

---

## 5. Mapa das telas

| ID | Tela | Propósito | Blocos principais |
| --- | --- | --- | --- |
| S1 | **Início** | Capturar agora e ver o pulso do acervo | Hero de buffer com dial, toggle e salvar; stat strip; recentes; auto-clip |
| S2 | **Biblioteca** | Encontrar, filtrar e agir sobre clipes locais | Cabeçalho + contagem; chips; busca; grid 4 col; hover; menu de contexto; paginação |
| S3 | **Player / Editor** | Assistir, cortar e agir em um clipe | Vídeo + transporte; timeline com trim; painel de detalhes, ações e compartilhamento local |
| S4 | **Ajustes** | Configurar captura, auto-clip, áudio, storage, atalhos e aparência | Grid de cards 2 col; toggles; sliders; selects; path picker; keycaps; card local-first |
| S5 | **Onboarding** | Primeira configuração em 3 passos | Painel de marca; progresso; passo 2 com tela, pasta, buffer; pular/voltar/continuar |
| S6 | **Estados e toasts** | Cobrir o que costuma faltar | Biblioteca vazia; busca sem resultado; toasts; editor sem clipe; tooltip; estados de botões e controles |

Referência visual completa: `docs/design/mockup/index.html`.

---

## 6. Acessibilidade

### 6.1 Contraste (WCAG 2.2 AA)

| Par | Ratio | Resultado |
| --- | --- | --- |
| `Text` sobre `Surface` | 16,7:1 | AAA |
| `Muted` sobre `Surface` | 7,6:1 | AAA |
| `Meta` sobre `Surface` | 5,3:1 | AA |
| `Meta` sobre `Bg` | 5,6:1 | AA |
| `VioletSoft` sobre `Surface` | 6,9:1 | AA |
| `Magenta` sobre `Surface` | 6,1:1 | AA |
| `Cyan` sobre `Surface` | 12,6:1 | AAA |
| `Coral` sobre `Surface` | 6,7:1 | AA |
| Branco sobre `ActionGradient` | 4,7:1 (pior stop) | AA |
| `#FFB6B6` sobre pill REC | 11:1 | AAA |
| `#DCCEFF` sobre chip ativo | 11,7:1 | AAA |
| `Meta` sobre toast | 4,9:1 | AA |
| `Violet` puro sobre `Surface` | 4,4:1 | **Só graphics**; não usar em texto pequeno |

### 6.2 Foco e teclado

- Foco visível sempre: anel de 2 px `#A78BFA` com offset de 2 px; em superfícies claras (thumbnail), anel branco interno de 1 px.
- Nunca remover o foco. `FocusVisualStyle` próprio no WPF.
- Ordem de tabulação: sidebar → topbar → conteúdo → ações do painel.
- Atalhos globais: `Ctrl+Alt+S` salvar clipe, `Ctrl+Alt+B` buffer, `Ctrl+Alt+L` biblioteca, `Ctrl+Alt+E` editor.
- Contexto: `Ctrl+K` busca, setas navegam no grid, `Enter` abre, `F` favorita, `Del` exclui, `Esc` fecha menu/diálogo, `Space` play/pause, `I`/`O` marcam entrada/saída, `←/→` busca 1 s (`Shift` = 5 s).
- Menus e toasts: `Esc` fecha; toasts anunciados por leitor de tela.

### 6.3 Alvos, cor e conteúdo

- Alvo mínimo: 32×32 para ponteiro; 24×24 é o piso absoluto; 44×44 recomendado em onboarding e ações destrutivas.
- Cor nunca é o único sinal: REC tem dot + rótulo + tempo; trigger tem texto; nav ativa tem barra + fundo + ícone.
- Ícones puramente decorativos: `AutomationProperties.IsOffscreenBehavior`/`aria-hidden` equivalentes; controles têm `AutomationProperties.Name`.
- Texto escalável: nenhum controle com altura fixa dependente de texto; layouts crescem com fonte do sistema.
- Movimento: respeitar a preferência do sistema; loops desligam; nada pisca mais de 3 vezes por segundo.
- Vídeo: controles acessíveis por teclado; timeline com valor anunciado (`00:04.2 de 00:32.0`).

---

## 7. Voz e microcopy

PT-BR, sentence case, verbo no que a ação faz. Sem exclamação, sem "nuvem", sem "conta" a não ser para dizer que ela não existe.

**Bom**
- "Salvar clipe", "Salvar corte como novo", "Exportar MP4", "Abrir pasta".
- "Nada por aqui. Nenhum clipe corresponde a 'nexus' com os filtros ativos."
- "Não foi possível exportar. Sem espaço em D:\Clipwave. Libere 1,2 GB e tente de novo."
- "Seus clipes não saem daqui. Sem conta, sem nuvem."
- "Buffer ativo · 30 s", "Auto-clip ativado".

**Evitar**
- "Ops! Algo deu errado :(" → diga o que falhou e como resolver.
- "Enviar para a nuvem", "Fazer login", "Sincronizar conta".
- "Clique aqui", "Saiba mais" sozinho.
- Nomes internos: "RecordBufferService" → "Buffer do replay".

Vocabulário fixo: **clipe**, **buffer**, **auto-clip**, **corte**, **linha do tempo**, **biblioteca**, **jogo**, **pasta dos clipes**.

---

## 8. O que NÃO se copia do Medal

O Medal é referência de categoria, não de solução. Não copiamos:

- **Marca**: logo, monograma, wordmark, tagline, paleta, gradiente ou tipografia.
- **Telas e layout**: composição de home, biblioteca, player, cards, sidebar, onboarding ou qualquer tela "parecida com a deles".
- **Copy e tom**: textos, nomes de features, humor, mensagens de marketing.
- **Assets**: ícones, ilustrações, thumbnails, vídeos, emojis, stickers, elementos 3D.
- **Modelo de produto**: conta, nuvem, perfil público, feed social, embeds, comunidade, leaderboards.
- **Fluxos**: o onboarding deles, upsell, captura de conta, social sharing.
- **Detalhes de execução**: bordas com o mesmo raio em tudo, glassmorphism, cartões idênticos, navegação copiada.

**Guardrails de originalidade**
- A assinatura do Clipwave é a onda + o buffer dial + a timeline com envelope de áudio.
- Todo texto é PT-BR e escrito para este produto.
- O modelo é local-first: compartilhar = abrir pasta ou copiar caminho.
- Não usar "Medal" na UI, em copy ou em metadados; não sugerir afiliação.

**Anti-padrões de "gamer premium"** que também recusamos: RGB arco-íris, glow em todo texto, glass em toda superfície, emoji como ícone, cards todas iguais, gradientes saturados atrás de conteúdo, fontes "tech" ilegíveis em corpo.

---

## 9. Implementação em WPF

- **Tokens**: migrar `Themes/Tokens.xaml` para os valores desta especificação (Bg, Surface, Elevated, Border, Text, Muted, Meta, Violet, VioletSoft, Magenta, Cyan, Coral + gradientes e raios). Fonte da verdade continua sendo o XAML.
- **Tipografia**: `Themes/Typography.xaml` com estilos `Caption`, `Small`, `Body`, `BodyLg`, `H3`, `H2`, `H1`, `Display`, `Mono`; embarcar Space Grotesk/Inter localmente ou cair para Segoe UI Variable.
- **Controles**: `Themes/Controls.xaml` com templates completos (Button, ToggleSwitch, Slider, Chip, SearchBox, Select, Segmented, Tooltip, Toast, ContextMenu, ScrollBar). Nenhum chrome padrão do WPF deve vazar.
- **Ícones**: `Themes/Icons.xaml` com `Geometry` 24×24, stroke 1,7 e cantos redondos; nada de icon font ou pacote web.
- **Efeitos**: no máximo dois `DropShadowEffect` grandes por tela (janela/popover). Preferir gradientes e bordas a `BlurEffect` em superfícies grandes.
- **Animação**: Storyboards de 120–200 ms, `EasingFunction` ease-out; loops de REC/equalizador desligados quando o sistema pede menos animação.
- **Acessibilidade**: `AutomationProperties.Name` em todo controle interativo, `KeyboardNavigation` explícito, foco visual customizado, alvos 32+.
- **Performance**: virtualizar o grid da biblioteca; thumbnails decodificadas em 2× para 150% DPI; evitar blur em itens reciclados.
- **Responsivo**: 1040 px é o mínimo; sidebar colapsa para rail, editor empilha painel, ajustes viram 1 coluna.

**Critério de aceite visual**: abrir o mockup ao lado do app e comparar superfícies, tipografia, raios, estados e densidade. Nenhum botão padrão do WPF, nenhuma borda "quadrada" sem intenção, nenhuma tela com mais de um glow ambiente.

---

*Mockup: `docs/design/mockup/index.html` · Instruções: `docs/design/mockup/README.md` · Dezembro de 2026.*
