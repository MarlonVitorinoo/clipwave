# Design

Design system do Clipwave, agora inteiramente nativo em XAML. Componentes e estados vivem em `src/Clipwave.App/Themes/`.

## Direção

Tema escuro "neon tide": superfícies profundas, acento em gradiente ciano→violeta e coral reservado para gravação. Games-friendly sem copiar o Medal: tipografia condensada, cards com cantos generosos e um rail de navegação com indicador luminoso.

## Tokens

Fonte da verdade: `src/Clipwave.App/Themes/Tokens.xaml`.

| Token | Valor | Uso |
| --- | --- | --- |
| `BgBrush` | `#08090F` | fundo do app |
| `SurfaceBrush` | `#0F1120` | cards e painéis |
| `SurfaceRaisedBrush` | `#151830` | camadas elevadas, item ativo |
| `BorderBrush` | `#232846` | bordas e divisores |
| `TextBrush` | `#F2F3FA` | texto principal |
| `MutedBrush` | `#8B90AD` | texto secundário |
| `CyanBrush` | `#6EE7FF` | início do gradiente |
| `VioletBrush` | `#8B5CF6` | fim do gradiente |
| `CoralBrush` | `#FF6B6B` | gravação / perigo |
| `AmberBrush` | `#FFB86B` | avisos |
| `AccentGradient` | ciano→violeta (diagonal) | identidade, logo, indicador |
| `RadiusSm/Md/Lg` | `10/16/24` | cantos |

## Tipografia

- Display: Bahnschrift (Windows), fallback Segoe UI.
- Texto: Segoe UI.
- Mono: Consolas (paths e valores técnicos).
- Nenhuma fonte externa obrigatória - sem `@fontsource`, sem CDN.

## Componentes (`Themes/Controls.xaml` e `Controls/`)

- `PrimaryButton`, `GhostButton`, `SubtleButton`, `LinkButton`, `RecordButton`.
- `IconButton` (ícone `Geometry` própria), `ToggleSwitch`, `Slider`, `ScrollBar` slim, `ToolTip`.
- `SearchBox` com placeholder, `SegmentedList` (pills horizontais).
- `ClipCard`, `StatusPill`, `ToastHost`, `SidebarRail`.
- Cards: `CardStyle`, `StatCardStyle`, `HeroCardStyle`.

## Ícones

`Themes/Icons.xaml` - `Geometry` vetoriais originais em viewBox 24×24 (home, biblioteca, settings, play, star, trash, folder, search, close, minimize, maximize, chevrons, sparkle, shield, wave, gamepad, clock, hard drive, check, warning, info, plus, record). Nada de biblioteca de ícones web.

## Janela

`WindowChrome` com title bar customizada (48 px), botões próprios de minimizar/maximizar/fechar, rail de 220 px e área de conteúdo com brilho radial sutil. Cantos e sombras discretos.

## Princípios

1. Escuro por padrão, contraste confortável.
2. Acento com propósito: gradiente para identidade, coral só para gravar/parar.
3. Movimento discreto; a UI não compete com o gameplay.
4. Acessibilidade: foco visível, alvos grandes, `AutomationProperties.Name` nos controles interativos.
