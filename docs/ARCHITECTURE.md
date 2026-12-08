# Arquitetura

Estado atual do Clipwave: fundação nativa em C#/.NET 8 + WPF - domínio, armazenamento, shell MVVM e testes. Captura, replay buffer e editor ainda não existem (ver Roadmap).

## Visão

Clipwave é um app **nativo Windows** local-first: captura a tela/áudio, mantém um buffer de replay, detecta eventos de jogo e gera clipes editáveis. Todo o processamento de mídia acontece na máquina do usuário, e nenhum dado sai dela.

```text
Game / API de eventos ──► Clipwave.App (serviços, view models) ──► Clipwave.Core (settings, clipes, paths)
                                   │
                                   └──► D:\Clipwave (clips, thumbnails, logs, buffer, settings)
```

Nada de webview, nada de processo renderer: a UI é XAML compilado para um processo WPF único.

## Camadas

```text
src/
├─ Clipwave.Core/        class library net8.0-windows, sem dependência de WPF
│  ├─ Models/            AppSettings, ClipMeta, GameEvent, CaptureSourceInfo, enums
│  ├─ Storage/           AppPaths, SettingsStore, ClipStore, ISettingsStore, IClipStore, JsonDefaults
│  └─ Logging/           AppLogger (arquivo, best effort)
└─ Clipwave.App/         WPF (WinExe, x64)
   ├─ App.xaml(.cs)      Application, composição de DI, tema
   ├─ MainWindow.xaml   shell: title bar custom (WindowChrome), rail, conteúdo, toasts
   ├─ Views/            HomeView, LibraryView, SettingsView, OnboardingView
   ├─ ViewModels/       MainViewModel, HomeViewModel, LibraryViewModel, SettingsViewModel, OnboardingViewModel
   ├─ Controls/         ClipCard, ToggleSwitch, IconButton, ToastHost, StatusPill, SidebarRail
   ├─ Themes/           Tokens.xaml, Typography.xaml, Controls.xaml, Icons.xaml
   ├─ Converters/       Bool→Visibility inverso, Null→Visibility, Igualdade→Visibility
   ├─ Services/         NavigationService, DialogService, NotificationService, AppState
   └─ Assets/           (fontes opcionais; a UI usa Segoe UI/Bahnschrift do Windows)
```

Regra de dependência: `Clipwave.Core` não conhece WPF; `Clipwave.App` depende de `Core`, nunca o contrário.

## Composição e DI

`App.OnStartup` monta um `ServiceCollection` (`Microsoft.Extensions.DependencyInjection`) e resolve a janela:

| Serviço | Ciclo de vida | Papel |
| --- | --- | --- |
| `AppPaths` | singleton | raiz de dados validada (nunca em C:) |
| `AppLogger` | singleton | log em arquivo |
| `ISettingsStore` → `SettingsStore` | singleton | `settings/settings.json` |
| `IClipStore` → `ClipStore` | singleton | índice `clips.json` + mídia |
| `AppState` | singleton | estado de captura (pill, hero, Home) |
| `NavigationService` | singleton | troca de view model no shell |
| `DialogService` | singleton | MessageBox, seletor de pasta, shell |
| `NotificationService` | singleton | toasts |
| ViewModels | singleton | um por tela + `MainViewModel` |

Não há `Microsoft.Extensions.Hosting`: é um app desktop, não um serviço hospedado.

## Fluxo MVVM

```text
SidebarRail (ListBox) ── SelectedItem ──► MainViewModel.SelectedNav
                                              │ NavigationService.Navigate(vm)
                                              ▼
                                     MainViewModel.CurrentView
                                              │ ContentControl + DataTemplate (VM → View)
                                              ▼
                                     HomeView / LibraryView / SettingsView / OnboardingView
```

- Views não acessam serviços: tudo passa pelo view model (DataContext herdado do `DataTemplate`).
- Comandos via `[RelayCommand]`/`[ObservableProperty]` do CommunityToolkit.Mvvm.
- Eventos de store (`IClipStore.Changed`) atualizam as listas observáveis.
- Operações de janela (arrastar, minimizar, maximizar) ficam no code-behind do `MainWindow` - é papel da view.

## Tema e design system

Tema escuro "neon tide", 100% XAML:

- `Themes/Tokens.xaml` - cores, brushes, gradientes, raios (10/16/24).
- `Themes/Typography.xaml` - estilos de texto (Bahnschrift/Segoe UI, sem fonte externa obrigatória).
- `Themes/Icons.xaml` - ícones como `Geometry` vetorial própria (nada de biblioteca web).
- `Themes/Controls.xaml` - templates de botão, IconButton, ToggleSwitch, Slider, ScrollBar, ToolTip, cards e listas.

A janela usa `WindowChrome` (title bar customizada) com cantos/realces próprios; os botões de janela são nossos.

## Armazenamento

Raiz configurável por `CLIPWAVE_DATA_DIR` (padrão `D:\Clipwave`; **nunca** em C: - `AppPaths` lança `InvalidOperationException`):

```text
clips/                    arquivos de clipe
thumbnails/               capas
logs/clipwave.log         log do app
buffer/                   replay buffer (futuro)
settings/settings.json    configurações
clips.json                índice da biblioteca
```

- Escrita atômica (tmp + rename) para settings e índice.
- Settings: defaults → merge parcial do JSON gravado → validação de faixas → fallback para defaults se o arquivo estiver corrompido.
- Índice de clipes: se corrompido, é renomeado para `clips.json.corrupt-<timestamp>` em vez de sobrescrever o histórico; nomes de arquivo são `slug_game_yyyy-MM-dd_HH-mm-ss_trigger.mp4` (acentos transliterados, dedupe com sufixo).
- `delete` é o único caminho que remove mídia.

## Captura (planejada)

- Vídeo: Windows Graphics Capture via `ScreenRecorderLib`, codificação em Media Foundation (H.264/MP4).
- Áudio: WASAPI via NAudio (loopback do jogo + microfone, tracks separáveis).
- Replay buffer: sessão contínua em disco (`buffer/`) com ring de segmentos; salvar copia a janela de segundos pedida.
- O projeto App é **x64** (interop nativo da captura exige plataforma explícita).

## API de eventos (planejada)

HTTP local em `127.0.0.1:47100` (porta em `privacy.eventApiPort`), bind somente loopback, body máximo 64 KB, token Bearer opcional:

- `POST /event` - `{ "game"?: string, "type": string, "detail"?: string }` → `204` (vira `GameEvent` com `ts` carimbado).
- `GET /health` - `{ "ok": true, "app": "Clipwave" }`.

O evento alimenta o auto-clip quando ele existir.

## Testes

`dotnet test` (xUnit) cobre o Core:

- `AppPaths`: recusa C: (qualquer caixa/separador), cria subpastas, respeita `CLIPWAVE_DATA_DIR`.
- `SettingsStore`: defaults, patch parcial, validação de faixa, reset, JSON inválido → fallback.
- `ClipStore`: nome seguro com acentos/espaços/símbolos, dedupe, add/list/filtro/ordenação/paginação, update, delete, quarentena de índice corrompido.

Fixtures ficam em `.test-tmp/` (gitignored) e são removidas no dispose de cada teste.

## Roadmap

1. ~~Fundação nativa: domínio + shell WPF + testes~~ (atual).
2. Seleção de fonte e captura (vídeo + áudio).
3. Replay buffer em disco com atalho global.
4. Auto-clip consumindo eventos/áudio/cena.
5. Biblioteca com thumbnails reais.
6. Editor e export.
