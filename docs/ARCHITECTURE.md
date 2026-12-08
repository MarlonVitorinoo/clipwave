# Arquitetura

Esqueleto da arquitetura do Clipwave. Será preenchido conforme as features forem implementadas.

## Visão

Clipwave é um app Electron local-first: captura a tela, mantém um buffer de replay, detecta eventos de jogo e gera clipes editáveis. Todo o processamento de mídia acontece na máquina do usuário (ffmpeg).

```text
Game / API de eventos ──► main (captura, buffer, clipes) ──► preload ──► renderer (UI)
                                   │
                                   └──► D:\Clipwave (clips, thumbnails, logs, buffer, settings)
```

## Processos Electron

### main (`src/main`)

Dono da janela, do ciclo de vida do app e de tudo que toca o sistema: captura, arquivos, ffmpeg e API local. Serviços ficam em `src/main/services`.

- `services/paths.ts` — diretórios de dados runtime, sempre fora do C:.
- `services/logger.ts` — log em arquivo e console.

### preload (`src/preload`)

Ponte mínima via `contextBridge`. Expõe apenas o necessário ao renderer; `nodeIntegration` fica desligado e `contextIsolation` ligado.

### renderer (`src/renderer`)

UI React 18. Não acessa Node diretamente; fala com o main por IPC tipado (`src/shared/ipc-channels.ts`).

## Captura

TODO: escolher a estratégia (desktopCapturer + MediaRecorder no renderer, ou captura nativa no main), seleção de fonte, áudio do sistema, permissões do Windows.

## Replay buffer

TODO: buffer circular em disco em `buffer/`, segmentos curtos, atalho global, descarte de segmentos antigos, salvamento dos últimos N segundos em `clips/`.

## Auto-clip

TODO: regras de detecção (eventos de jogo, kill/death, picos de áudio), janela de contexto antes/depois do evento, nomes e tags automáticos.

## Armazenamento

Raiz configurável por `CLIPWAVE_DATA_DIR` (padrão `D:\Clipwave`):

```text
clips/        clipes salvos
thumbnails/   capas geradas
logs/         logs do app
buffer/       segmentos temporários do replay buffer
settings/     configurações e índices
```

TODO: formato do índice (JSON/SQLite), retenção, limpeza e limites de espaço.

## API de eventos de jogo

Servidor HTTP local na porta `47100` (`EVENT_API_PORT`), escutando só em localhost. Jogos e integrações enviam eventos (ex.: `POST /events`) que alimentam o auto-clip.

TODO: contrato dos eventos, autenticação por token local, rate limit.

## Roadmap de código

1. Shell do app + design tokens (atual).
2. Seleção de fonte e captura básica.
3. Replay buffer com atalho global.
4. API de eventos + auto-clip.
5. Biblioteca de clipes.
6. Editor e export.
