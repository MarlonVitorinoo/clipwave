# Roadmap

## MVP

- [ ] Captura de tela e áudio com seletor de fonte (Windows Graphics Capture + WASAPI)
- [ ] Replay buffer com atalho global e tempo configurável
- [ ] Salvamento manual de clipe
- [ ] API local de eventos (porta 47100) e auto-clip básico
- [x] Biblioteca de clipes com índice, filtros e busca
- [ ] Thumbnails e metadados de mídia (Media Foundation)
- [ ] Editor mínimo: trim e export
- [ ] Instalador Windows (MSIX ou WiX)

## Fundação (concluída)

- [x] Domínio em C# (.NET 8) com models equivalentes ao contrato original
- [x] SettingsStore e ClipStore com escrita atômica e validação
- [x] AppPaths local-first (fora de C:)
- [x] Shell WPF com tema próprio, rail e janela customizada
- [x] MVVM + DI, navegação e toasts
- [x] Testes xUnit do Core

## Futuro

- [ ] Editor completo: crop, velocidade, texto, overlay de webcam
- [ ] Detecção por áudio e visão, além de eventos de jogo
- [ ] Integrações com OBS e Discord
- [ ] Compartilhamento (upload opcional, desligado por padrão)
- [ ] Temas e customização visual
- [ ] Suporte a macOS e Linux (fora do foco nativo Windows)

## Fora de escopo por enquanto

- Conta online obrigatória
- Nuvem como armazenamento padrão
- Streaming ao vivo
