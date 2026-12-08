# Arquitetura

Estado atual do Clipwave: contratos compartilhados, serviços do processo main e testes. Captura,
replay buffer e UI de produto ainda não existem (ver [Roadmap](#roadmap)).

## Visão

Clipwave é um app Electron local-first: captura a tela, mantém um buffer de replay, detecta eventos
de jogo e gera clipes editáveis. Todo o processamento de mídia acontece na máquina do usuário
(ffmpeg), e nenhum dado sai dela.

```text
Game / API de eventos ──► main (settings, clipes, ffmpeg, atalhos) ──► preload ──► renderer (UI)
                                   │
                                   └──► D:\Clipwave (clips, thumbnails, logs, buffer, settings)
```

## Processos Electron

### main (`src/main`)

Dono da janela, do ciclo de vida do app e de tudo que toca o sistema: arquivos, ffmpeg, API local e
atalhos globais.

| Arquivo | Responsabilidade |
| --- | --- |
| `index.ts` | Orquestra o boot (`app.whenReady`): instancia os serviços, registra IPC, cria janela/tray e limpa tudo no quit. Single instance lock; `userData`/`crashDumps` redirecionados para fora do C:. |
| `ipc.ts` | Todos os handlers `ipcMain.handle` do contrato, com validação zod de entrada, autorização restrita à janela principal e retorno `Resultado<T>` (erros nunca cruzam o IPC como exceção). |
| `services/paths.ts` | Diretórios runtime (padrão `D:\Clipwave`, override `CLIPWAVE_DATA_DIR`; recusa caminhos em C:). |
| `services/logger.ts` | Log em arquivo (`logs/clipwave.log`) e console. |
| `services/settings-store.ts` | `settings.json` com defaults, merge profundo, validação zod, `patch()`/`reset()` e escrita atômica (tmp + rename). |
| `services/clip-store.ts` | Biblioteca de clipes indexada em `clips.json`: add/list/filtro/paginação/get/update/delete, nomes de arquivo seguros e deduplicados, remoção de arquivo + thumb só em delete explícito. |
| `services/ffmpeg.ts` | Binário via `ffmpeg-static` (unpacked do asar no build): `probe`, `thumbnail`, `trim` (copy → fallback reencode) e `toMp4`. Fila serializada, timeout por job e kill no quit. |
| `services/event-server.ts` | HTTP local em `127.0.0.1:47100`: `POST /event`, `GET /health`, token Bearer opcional, bind só loopback. |
| `services/shortcuts.ts` | Atalhos globais a partir de settings (F8/F9/F10 por padrão), re-registro ao mudar settings, conflitos reportados ao renderer. |
| `services/tray.ts` | Tray com Abrir / Salvar clipe / Buffer / Auto-clip / Sair; ícone `resources/tray.png` se existir, senão imagem vazia. |
| `services/window.ts` | Janela 1440×900 (mín. 1100×700), `show: false` + `ready-to-show`, close-to-tray e restauração no second instance. |

### preload (`src/preload`)

Ponte mínima via `contextBridge`: expõe `window.api` tipado (`WindowApi`), com `invoke` para
request/response e `subscribe` para pushes (cada subscribe devolve a função de unsubscribe).
`nodeIntegration` desligado e `contextIsolation` ligado.

### renderer (`src/renderer`)

UI React 18 (ainda só a splash). Não acessa Node; fala com o main pelo `window.api`.

## Contratos compartilhados (`src/shared`)

- `types.ts` — modelos do domínio: `ClipMeta`, `ClipFilter`, `ClipListPage`, `ClipUpdate`,
  `CaptureSource`, `VideoPreset`, `AppSettings` (capture/audio/replay/autoClip/storage/hotkeys/ui/privacy),
  `GameEvent`, `SaveClipRequest`, `HotkeyAction`, `HotkeyConflict`, `BufferState`, `SystemInfo`,
  `Resultado<T>` e `WindowApi`.
- `ipc-channels.ts` — canais tipados de invoke e de push (`settings:subscribe`,
  `famevents:subscribe`, `hotkey:triggered`, `hotkey:conflict`, `buffer:state`).
- `constants.ts` — limites (buffer máx. 2 GB, 15–600 s, página máx. 200), presets de bitrate por
  resolução/fps, extensão por codec, hotkeys padrão e porta da API de eventos.

## Armazenamento

Raiz configurável por `CLIPWAVE_DATA_DIR` (padrão `D:\Clipwave`; nunca em C:):

```text
clips/        arquivos de clipe            settings/settings.json   configurações
thumbnails/   capas PNG                    clips.json               índice da biblioteca
logs/         logs do app                 buffer/                  replay buffer (futuro)
userData/     perfil Chromium
```

Índice e settings são gravados de forma atômica. O índice é validado com zod ao carregar; se estiver
corrompido é renomeado para `clips.json.corrupt-<timestamp>` em vez de sobrescrever o histórico.

## Fluxo IPC

```text
renderer ── window.api.clips.list(filter) ──► ipcRenderer.invoke('clips:list', filter)
   main ◄── ipcMain.handle('clips:list') ── zod parse ── autoriza sender ── ClipStore.list
   main ──► { ok: true, data: { items, total, page, pageSize } } │ { ok: false, error }
renderer ◄── Promise<Resultado<ClipListPage>>
```

Pushes (main → renderer):

| Canal | Payload | Quando |
| --- | --- | --- |
| `settings:subscribe` | `AppSettings` | settings mudou |
| `famevents:subscribe` | `GameEvent` | evento recebido da API local |
| `hotkey:triggered` | `HotkeyAction` | atalho global pressionado |
| `hotkey:conflict` | `HotkeyConflict` | acelerador já usado por outro app |
| `buffer:state` | `BufferState` | buffer ligado/desligado (e no load da janela) |

## API de eventos de jogo

Servidor HTTP local (`event-server.ts`) escutando **apenas** em `127.0.0.1`, na porta
`privacy.eventApiPort` (padrão `47100`, constante `EVENT_API_PORT`). Ativo só quando
`autoClip.eventApi` está ligado. Body máximo 64 KB.

- `POST /event` — JSON `{ "game"?: string, "type": string, "detail"?: string }`; responde `204`.
  Se `privacy.eventApiToken` estiver definido, exige `Authorization: Bearer <token>` (senão `401`).
  Payload inválido → `400`.
- `GET /health` → `{ "ok": true, "app": "Clipwave" }`.

```bash
curl -X POST http://127.0.0.1:47100/event \
  -H "Content-Type: application/json" \
  -d '{"game":"Valorant","type":"ace","detail":"1v5"}'
# HTTP/1.1 204 No Content

# Com token configurado:
curl -X POST http://127.0.0.1:47100/event \
  -H "Content-Type: application/json" \
  -H "Authorization: Bearer <token>" \
  -d '{"type":"goal","detail":"2-1"}'

curl http://127.0.0.1:47100/health
# {"ok":true,"app":"Clipwave"}
```

O evento vira `GameEvent` (`ts` carimbado pelo app) e é empurrado ao renderer em
`famevents:subscribe`; o auto-clip vai consumi-lo quando existir.

## Atalhos e tray

Atalhos globais padrão: `F8` salvar clipe, `F9` ligar/desligar buffer, `F10` ligar/desligar
auto-clip. São re-registrados a cada mudança de settings; conflitos viram `hotkey:conflict`.
O tray espelha Buffer/Auto-clip com checkboxes e o clique abre a janela.

## Testes

`npm test` (vitest) cobre: naming/dedupe/filtros/delete do `ClipStore`, defaults/merge/reset/
validação do `SettingsStore`, rotas/token/bind loopback do `EventServer`, e `probe`/`thumbnail`/
`trim` do ffmpeg com um vídeo gerado na hora. Fixtures ficam em `.test-tmp/` (gitignored) e são
removidas em `afterAll`.

## Roadmap

1. ~~Shell do app + contratos + serviços main~~ (atual).
2. Seleção de fonte e captura (desktopCapturer já exposto via `capture:sources`).
3. Replay buffer em disco com atalho global.
4. Auto-clip consumindo eventos/áudio/cena.
5. Biblioteca de clipes (UI).
6. Editor e export.
