# Clipwave

> Capture the wave.

Clipwave é um app desktop open-source (Windows) para **capturar, auto-clipar, organizar e editar clipes de gameplay** em um só lugar. A inspiração é a categoria de apps como o Medal.tv, mas todo o código é original.

Este repositório está na fundação: a estrutura Electron + React existe, as telas reais vêm a seguir.

## Por que Clipwave

- **Local-first**: seus clipes ficam na sua máquina, não em uma nuvem de terceiros.
- **Auto-clip**: momentos interessantes são detectados por eventos do jogo (API local de eventos) em vez de você apertar o atalho tarde demais.
- **Replay buffer**: grava em loop e salva só os últimos segundos quando algo acontece.
- **Open-source**: MIT, feito para a comunidade de jogos.

## Features planejadas

- [ ] Captura de tela e áudio com seleção de fonte
- [ ] Replay buffer com atalho global
- [ ] Auto-clip por eventos de jogo (API local na porta 47100)
- [ ] Biblioteca de clipes com thumbnails, tags e busca
- [ ] Editor leve: trim, crop, velocidade e export
- [ ] Compartilhamento local (abrir pasta, copiar link do arquivo)

Detalhes de prioridade em [docs/ROADMAP.md](docs/ROADMAP.md).

## Stack

| Camada | Tecnologia |
| --- | --- |
| Shell desktop | Electron |
| Build | electron-vite + Vite |
| UI | React 18 + TypeScript (strict) |
| Estado | Zustand |
| Validação | Zod |
| Ícones | lucide-react |
| Tipografia | Space Grotesk + Inter (@fontsource) |
| Vídeo | ffmpeg-static |
| Testes | Vitest |
| Empacotamento | electron-builder (NSIS + portable) |

## Comandos

```powershell
npm install
npm run dev        # app em modo desenvolvimento
npm run build      # build de produção em out/
npm run typecheck  # TypeScript strict dos dois projetos
npm test           # Vitest
npm run dist       # instalador NSIS + portable
```

Em Windows, os scripts em `scripts/` já configuram caches e TEMP fora do disco do sistema:

```powershell
./scripts/dev.ps1
./scripts/build.ps1
./scripts/test.ps1
```

## Privacidade

Clipwave é local-first: clipes, thumbnails, logs e configurações ficam em `D:\Clipwave` (ou no diretório definido por `CLIPWAVE_DATA_DIR`). Nada é enviado para servidores por padrão. A API de eventos escuta apenas em localhost.

## Estrutura

```text
src/main       processo principal (janela, serviços, captura)
src/preload    ponte segura para o renderer
src/renderer   UI React
src/shared     tipos, constantes e canais IPC
docs           arquitetura, roadmap e design
tests          testes Vitest
```

## English summary

Clipwave is an open-source Windows desktop app for capturing, auto-clipping, organizing and editing gameplay clips. It is local-first, built with Electron, electron-vite, React 18 and TypeScript (strict), and packaged with electron-builder. This initial commit is the project foundation: app shell, shared types, design tokens and tooling.

## Licença

MIT © JapaFlow Studio
