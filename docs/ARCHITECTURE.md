# Arquitetura

Estado atual do Clipwave: app nativo em C#/.NET 8 + WPF com captura real - replay buffer em disco, detecção de highlight por áudio, API local de eventos, atalhos globais e integração de clipes na biblioteca. A biblioteca tem thumbnails reais, player embutido, editor de corte e export MP4.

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
│  ├─ Capture/           CaptureService, CaptureSourceCatalog, CaptureOptionsFactory, AudioMonitor,
│  │                     HighlightDetector, GameEventServer, HotkeyManager, FfmpegTool, ClipNames,
│  │                     ThumbnailService (ffmpeg → capas no índice)
│  ├─ Editing/           ClipEditMath (trim/duração/formatação, puro)
│  └─ Logging/           AppLogger (arquivo, best effort)
└─ Clipwave.App/         WPF (WinExe, x64)
   ├─ App.xaml(.cs)      Application, composição de DI, tema
   ├─ MainWindow.xaml   shell: title bar custom (WindowChrome), rail, conteúdo, toasts
   ├─ Views/            HomeView, LibraryView, SettingsView, OnboardingView, PromptDialog (confirm/input temático)
   ├─ ViewModels/       MainViewModel, HomeViewModel, LibraryViewModel, ClipItemViewModel, SettingsViewModel, OnboardingViewModel
   ├─ Controls/         ClipCard, ToggleSwitch, IconButton, ToastHost, StatusPill, SidebarRail
   ├─ Themes/           Tokens.xaml, Typography.xaml, Controls.xaml, Icons.xaml
   ├─ Converters/       Bool→Visibility inverso, Null→Visibility, Igualdade→Visibility
   ├─ Services/         NavigationService, DialogService, NotificationService, AppState,
    │                    CaptureCoordinator, TrayService, UiThread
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
| `IFfmpegTool` → `FfmpegTool` | singleton | probe, trim, thumbnail, remux |
| `ThumbnailService` | singleton | gera capas com ffmpeg e grava no índice |
| `AppState` | singleton | estado de captura (pill, hero, Home) |
| `CaptureCoordinator` | singleton | dono da sessão de captura: buffer, auto-clip, atalhos, API de eventos e publicação na biblioteca |
| `TrayService` | criado no startup | NotifyIcon (Abrir/Salvar/Buffer/Sair) |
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

## Captura e replay buffer

Implementado em `Clipwave.Core/Capture` (ScreenRecorderLib 7.0.1 + NAudio 2.2.1 + ffmpeg):

- Vídeo: Windows Graphics Capture via `ScreenRecorderLib`, H.264 em Media Foundation com hardware encoder e fallback software (`H264VideoEncoder`, CBR, perfil High).
- Áudio: loopback WASAPI do sistema (volume de jogo) + microfone opcional, mixados em uma faixa estéreo de 192 kbps. `audio.separateTracks` não é suportado pela versão atual (o sink grava uma faixa só).
- `AudioMonitor` mede o RMS do loopback a cada ~50 ms (NAudio) sem gravar; alimenta a barra da Home e o `HighlightDetector`.
- O projeto App é **x64** (interop nativo da captura exige plataforma explícita); Core e testes também são x64.

### Detecção de primeiro plano e escolha da fonte

- `ForegroundWindowWatcher` (Core, Win32) lê a janela em primeiro plano a cada ~1 s e emite `ForegroundChanged` quando ela muda; o snapshot atual é reemitido para quem assina depois. Ignora o próprio Clipwave, explorer/shell, tooltips e janelas sem título, e processos protegidos (nome ilegível). Nunca lança: falha de leitura vira ausência de evento.
- `WindowStateClassifier` (puro) cruza `GetWindowRect`/`GetClientRect` com o retângulo do monitor da janela e o estilo (`WS_CAPTION`): cobrindo o monitor sem caption e com cliente do tamanho do monitor → fullscreen exclusivo; cobrindo o monitor com estilo de janela normal → borderless; senão janela. Como janela e monitor vêm da mesma sessão de DPI awareness, a escala cancela; o classificador só usa as métricas do monitor recebido.
- `CaptureSourceCatalog.ResolveBestSource` decide a fonte: `auto` usa o display do monitor em fullscreen exclusivo e tenta a janela do processo nos demais casos (borderless/janela); `window` força janela; `display` força monitor. `preferredSourceId` (seleção manual) vence qualquer modo. O retorno traz a fonte, o motivo e `fellBack` (fonte pedida indisponível).

### Estratégia do replay buffer

Gravação contínua em MP4 fragmentado (`IsFragmentedMp4Enabled`) em segmentos rolantes dentro de `buffer/`:

1. O arquivo em gravação é fMP4, então permanece legível até o último fragmento completo - mesmo sem `moov` final.
2. O `FileStream` é aberto pelo app com `FileShare.Read`, o que permite o ffmpeg ler o arquivo enquanto o encoder escreve (a sobrecarga `Record(string)` trava o arquivo de forma exclusiva).
3. Salvar = dois passes do ffmpeg sem parar a gravação: remux do arquivo completo para um temporário e corte da cauda pedida (`-ss ... -t ... -c copy`). Se o corte por copy não gerar vídeo válido, refaz com re-encode.
4. Rotação a cada `bufferSeconds + 15s`; o segmento anterior só é apagado quando o atual já cobre a janela. Uso de disco fica em torno de dois buffers.
5. Ao salvar uma janela que cruza a rotação, a cauda do segmento anterior e o início do atual são concatenados.

Limitações reais (honestas):

- A rotação para/inicia a captura: há um gap curto (finalização do encoder + startup) a cada ~2 minutos; conteúdo nesse intervalo não volta.
- O corte por copy alinha ao keyframe anterior: o clipe pode começar alguns segundos antes do pedido (nunca perde o momento). Se não houver keyframe utilizável, cai no re-encode.
- HDR: a ScreenRecorderLib 7.0.1 não expõe nenhuma opção HDR (o WGC entrega o que o Windows compõe); nada é configurado.
- `capture.resolution` é validado, mas só `native` é aplicado hoje.
- Windows protegidos (ex.: alguns players DRM) podem sair pretos - limitação do WGC.

## Biblioteca, thumbnails e edição

- **Capas reais**: `ThumbnailService` (Core) chama `ffmpeg -ss <t> -frames:v 1` em 640px de largura, grava `thumbnails/<id>.jpg` e anota `thumbnailFile`/`durationSec` no índice. As chamadas são serializadas por semáforo (o ffmpeg já roda uma por vez) e qualquer falha é logada e engolida: capa faltando nunca custa o clipe. O frame é ~1s (ou 20% em clipes curtos), sempre dentro da mídia. A biblioteca faz backfill em background para clipes antigos e a captura gera a capa logo após salvar.
- **Lista**: `ClipStore.List` filtra por busca (título, jogo, tags, arquivo, fonte), jogo, favorito, automático/manual e trigger, ordena e pagina; `ListGames` alimenta o combo de jogos. A ViewModel carrega por páginas de 24 com debounce de 200ms e descarta cargas canceladas por token.
- **Player + trim**: `LibraryView` hospeda um `MediaElement` e espelha o estado na ViewModel por eventos (`SeekRequested`, `CloseMediaRequested`). `ClipEditMath` normaliza o intervalo (`ClampTrim`), garante mínimo de 0,5s e formata tempo/tamanho; a UI só habilita as ações quando o intervalo é válido.
- **Salvar corte** cria um novo clipe (o original nunca é tocado). **Substituir** faz o trim para um temporário `.trim-*.mp4` dentro de `clips/` e só depois de o ffmpeg terminar libera o player e troca o arquivo via `IClipStore.ReplaceMediaAsync` (escrita em `.part` + rename atômico): uma falha no trim mantém o original intacto. A capa é regenerada com `force`.
- Exclusão remove mídia e capa; a capa gerada em background para um clipe já excluído é descartada.

## API de eventos

HTTP local em `127.0.0.1:47100` (porta em `privacy.eventApiPort`), bind somente loopback, body máximo 64 KB, token Bearer opcional (`privacy.eventApiToken`, comparação em tempo fixo e nunca logada):

- `POST /event` - `{ "game"?: string, "type": string, "detail"?: string }` → `204` (vira `GameEvent` com `ts` carimbado; `400` inválido, `401` token errado, `413` body grande).
- `GET /health` - `{ "ok": true, "app": "Clipwave" }`.

O evento alimenta o auto-clip (`ClipTrigger.AutoEvent`) quando `autoClip.enabled` e `autoClip.eventApi` estão ligados. Atalhos globais (`F8` salvar, `F9` buffer, `F10` auto-clip) usam `RegisterHotKey` em uma janela message-only do Core.

## Testes

`dotnet test` (xUnit) cobre o Core:

- `AppPaths`: recusa C: (qualquer caixa/separador), cria subpastas, respeita `CLIPWAVE_DATA_DIR`.
- `SettingsStore`: defaults, patch parcial, validação de faixa, reset, JSON inválido → fallback.
- `ClipStore`: nome seguro com acentos/espaços/símbolos, dedupe, add/list/filtro/ordenação/paginação, update, delete, quarentena de índice corrompido, filtro automático/manual, `ListGames` e substituição atômica de mídia.
- `ClipEditMath`: clamp do intervalo de corte, mínimo de 0,5s, arredondamento em ms, validação, formatação de tempo e tamanho.
- `ThumbnailService`: geração real com ffmpeg (quando disponível), persistência no índice após reload e escolha do instante do frame.
- `HighlightDetector`: silêncio não dispara, pico sustentado dispara no início do pico, cooldown, sensibilidade, baseline robusta a picos.
- `ClipNames`: slug seguro e dedupe.
- `GameEventServer`: porta efêmera, evento válido, 400, token, 413, 404.
- `FfmpegTool`: vídeo curto gerado pelo próprio ffmpeg (`lavfi testsrc+sine`) para probe, thumbnail, trim e tail; parsing do probe.
- `CaptureSourceCatalog`: tolerante - nunca lança, ainda que não haja GPU/sessão.
- `WindowStateClassifier`: janela, borderless, fullscreen, multi-monitor e retângulos com DPI.
- `CaptureResolution`: resolução automática (fullscreen → display, janela → janela), modos manuais, seleção preferida e fallbacks.
- `ForegroundWindowWatcher`: filtro puro (explorer, tooltip, processo protegido) e dispose seguro.
- `HotkeyManager`: parsing de aceleradores e conflito de registro.

Fixtures ficam em `.test-tmp/` (gitignored) e são removidas no dispose de cada teste.

## Roadmap

1. ~~Fundação nativa: domínio + shell WPF + testes~~.
2. ~~Seleção de fonte e captura (vídeo + áudio)~~.
3. ~~Replay buffer em disco com atalho global~~.
4. ~~Auto-clip consumindo eventos/áudio~~.
5. ~~Biblioteca com thumbnails reais~~.
6. Editor: player e trim ~~implementados~~; export MP4 sim; falta crop/velocidade/texto.
7. Auto-clip por mudança de cena; tracks de áudio separáveis.
