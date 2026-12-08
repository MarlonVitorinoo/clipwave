# Clipwave

> Capture the wave.

Clipwave é um app desktop **nativo Windows** (C#/.NET + WPF) para **capturar, auto-clipar, organizar e editar clipes de gameplay** em um só lugar. A inspiração é a categoria de apps como o Medal.tv, mas todo o código é original.

A fundação nativa está de pé: shell WPF com tema próprio, navegação MVVM, biblioteca, configurações e armazenamento local-first. Captura e replay buffer vêm nas próximas etapas.

## Por que Clipwave

- **Nativo Windows, sem webview**: UI em XAML/WPF de verdade, não um navegador disfarçado de app.
- **Local-first**: seus clipes ficam na sua máquina, não em uma nuvem de terceiros.
- **Auto-clip**: momentos interessantes são detectados por eventos do jogo (API local de eventos) em vez de você apertar o atalho tarde demais.
- **Replay buffer**: grava em loop e salva só os últimos segundos quando algo acontece.
- **Open-source**: MIT, feito para a comunidade de jogos.

## Features planejadas

- [ ] Captura de tela e áudio com seleção de fonte (Windows Graphics Capture + Media Foundation)
- [ ] Replay buffer com atalho global
- [ ] Auto-clip por eventos de jogo (API local na porta 47100)
- [x] Biblioteca de clipes com índice, filtros e busca
- [ ] Editor leve: trim, crop, velocidade e export
- [ ] Compartilhamento local (abrir pasta, copiar link do arquivo)

Detalhes de prioridade em [docs/ROADMAP.md](docs/ROADMAP.md).

## Stack

| Camada | Tecnologia |
| --- | --- |
| Runtime | .NET 8 (LTS), C# 12 |
| UI | WPF + XAML, MVVM com CommunityToolkit.Mvvm |
| Composição | Microsoft.Extensions.DependencyInjection |
| Captura (planejada) | ScreenRecorderLib (Windows Graphics Capture) + Media Foundation |
| Áudio (planejado) | NAudio (WASAPI) |
| Persistência | System.Text.Json (settings + índice de clipes) |
| Testes | xUnit |
| Empacotamento | MSIX/WiX (a definir) |

## Comandos

Requisito: .NET 8 SDK no Windows.

```powershell
./scripts/dev.ps1     # roda o app
./scripts/build.ps1   # dotnet build Clipwave.sln -c Debug
./scripts/test.ps1    # dotnet test

# ou direto:
dotnet build Clipwave.sln -c Debug
dotnet run --project src/Clipwave.App
dotnet test
```

Os scripts em `scripts/` configuram caches e TEMP fora do disco do sistema (`scripts/env.ps1`).

## Estrutura

```text
src/Clipwave.App     shell WPF: janela, views, viewmodels, controles, tema, serviços
src/Clipwave.Core    domínio puro: modelos, settings, índice de clipes, paths, logging
tests/Clipwave.Tests testes xUnit do Core
docs                 arquitetura, design e roadmap
scripts              env/build/dev/test (PowerShell)
```

## Privacidade

Clipwave é local-first: clipes, thumbnails, logs e configurações ficam em `D:\Clipwave` (ou no diretório definido por `CLIPWAVE_DATA_DIR`). Nada é enviado para servidores por padrão. A API de eventos escuta apenas em localhost.

## English summary

Clipwave is an open-source **native Windows** desktop app for capturing, auto-clipping, organizing and editing gameplay clips. It is local-first, built with C#/.NET 8 and WPF (XAML, no webview), MVVM via CommunityToolkit.Mvvm, and JSON persistence. Capture will use Windows Graphics Capture and Media Foundation. This stage ships the native foundation: themed shell, navigation, library, settings and storage.

## Licença

MIT © JapaFlow Studio
