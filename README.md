# Clipwave

> Capture the wave.

**Site: https://marlonvitorinoo.github.io/clipwave/**

Clipwave é um app desktop **nativo Windows** (C#/.NET + WPF) para **capturar, auto-clipar, organizar e editar clipes de gameplay** em um só lugar. A inspiração é a categoria de apps como o Medal.tv, mas todo o código é original.

A fundação nativa está de pé: shell WPF com tema próprio, navegação MVVM, biblioteca, configurações e armazenamento local-first. A captura também: replay buffer em disco, auto-clip por áudio e por eventos de jogo, atalhos globais e bandeja do sistema.

## Por que Clipwave

- **Nativo Windows, sem webview**: UI em XAML/WPF de verdade, não um navegador disfarçado de app.
- **Local-first**: seus clipes ficam na sua máquina, não em uma nuvem de terceiros.
- **Auto-clip**: momentos interessantes são detectados por eventos do jogo (API local de eventos) em vez de você apertar o atalho tarde demais.
- **Replay buffer**: grava em loop e salva só os últimos segundos quando algo acontece.
- **Open-source**: MIT, feito para a comunidade de jogos.

## Features

- [x] Captura de tela e áudio com seleção de fonte (Windows Graphics Capture + Media Foundation)
- [x] Replay buffer com atalho global
- [x] Auto-clip por eventos de jogo (API local na porta 47100) e por pico de áudio
- [x] Biblioteca de clipes com índice, filtros, busca e thumbnails reais geradas por ffmpeg
- [x] Editor leve: player embutido, trim (salvar corte como novo clipe ou substituir o original) e export MP4
- [x] Compartilhamento local (abrir pasta, copiar caminho do arquivo)
- [ ] Editor completo: crop, velocidade, texto e overlay de webcam

Detalhes de prioridade em [docs/ROADMAP.md](docs/ROADMAP.md).

## Baixar e instalar

Baixe a versão mais recente em **[github.com/MarlonVitorinoo/clipwave/releases/latest](https://github.com/MarlonVitorinoo/clipwave/releases/latest)**.

Requisitos: **Windows 10 ou 11, 64 bits (x64)**. O pacote é self-contained: não precisa instalar o .NET.

- **Instalador** - `ClipwaveSetup-<versao>.exe`: instala em `%LOCALAPPDATA%\Clipwave` (por usuário, sem admin), com atalhos no Menu Iniciar, entrada de desinstalação e opção de abrir o app ao final.
- **Portátil** - `clipwave-win-x64-<versao>.zip`: extraia onde quiser e rode `Clipwave.exe`; confira o `.sha256` ao lado antes de usar.

## Stack

| Camada | Tecnologia |
| --- | --- |
| Runtime | .NET 8 (LTS), C# 12 |
| UI | WPF + XAML, MVVM com CommunityToolkit.Mvvm |
| Composição | Microsoft.Extensions.DependencyInjection |
| Captura | ScreenRecorderLib (Windows Graphics Capture) + Media Foundation |
| Áudio | NAudio (WASAPI) |
| Mídia | ffmpeg estático em `tools/ffmpeg` (baixado por script) |
| Persistência | System.Text.Json (settings + índice de clipes) |
| Testes | xUnit |
| Empacotamento | Inno Setup (instalador) + zip portátil |

## Comandos

Requisito: .NET 8 SDK no Windows.

```powershell
./scripts/fetch-ffmpeg.ps1  # baixa o ffmpeg estático para tools/ffmpeg (necessário para o replay buffer)
./scripts/dev.ps1           # roda o app
./scripts/build.ps1         # dotnet build Clipwave.sln -c Debug
./scripts/test.ps1          # dotnet test

# ou direto:
dotnet build Clipwave.sln -c Debug
dotnet run --project src/Clipwave.App
dotnet test
```

Os scripts em `scripts/` configuram caches e TEMP fora do disco do sistema (`scripts/env.ps1`). O `ffmpeg` pode vir de `tools/ffmpeg/ffmpeg.exe` ou da variável `CLIPWAVE_FFMPEG` apontando para um executável.

## Estrutura

```text
src/Clipwave.App     shell WPF: janela, views, viewmodels, controles, tema, serviços
src/Clipwave.Core    domínio + captura: modelos, settings, índice de clipes, paths, replay buffer, ffmpeg, logging
tests/Clipwave.Tests testes xUnit do Core
docs                 arquitetura, design e roadmap
scripts              env/build/dev/test/fetch-ffmpeg (PowerShell)
tools/ffmpeg         binários do ffmpeg baixados (gitignored)
```

## Privacidade

Clipwave é local-first: clipes, thumbnails, logs e configurações ficam em `D:\Clipwave` (ou no diretório definido por `CLIPWAVE_DATA_DIR`). Nada é enviado para servidores por padrão. A API de eventos escuta apenas em localhost.

## English summary

Clipwave is an open-source **native Windows** desktop app for capturing, auto-clipping, organizing and editing gameplay clips. It is local-first, built with C#/.NET 8 and WPF (XAML, no webview), MVVM via CommunityToolkit.Mvvm, and JSON persistence. Capture uses Windows Graphics Capture and Media Foundation, with a disk-backed replay buffer, audio/event auto-clip, global hotkeys and a tray icon; ffmpeg (fetched into `tools/ffmpeg`) cuts the saved replays.

## Criador / Author

**Marlon Vitorino** - fundador do JapaFlow Studio, criador do Clipwave.

## Licença

MIT © JapaFlow Studio
