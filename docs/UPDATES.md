# Atualizações

O Clipwave se atualiza a partir de releases do GitHub: verifica, baixa com barra de progresso,
verifica o SHA-256, extrai e reinicia sozinho aplicando o pacote.

## Requisito: repositório público

O app consulta o feed sem token, então o repositório precisa ser **público**. Repositório
privado exigiria um token embutido (ou OAuth), o que exponha credenciais no binário - por isso
está fora do escopo por segurança.

## Feed

O campo **Ajustes → Atualizações → Feed de atualizações** aceita a base da API do GitHub:

```text
https://api.github.com/repos/<dono>/<repo>
```

O app consulta `GET {feed}/releases/latest`. Qualquer servidor compatível com o formato do
GitHub funciona (inclusive um servidor local nos testes):

```json
{
  "tag_name": "v0.3.0",
  "name": "Clipwave 0.3.0",
  "body": "## Novidades\n- ...",
  "html_url": "https://github.com/<dono>/<repo>/releases/tag/v0.3.0",
  "assets": [
    {
      "name": "clipwave-win-x64-0.3.0.zip",
      "browser_download_url": "https://github.com/.../clipwave-win-x64-0.3.0.zip",
      "size": 83886080,
      "digest": "sha256:<hex>"
    },
    {
      "name": "clipwave-win-x64-0.3.0.zip.sha256",
      "browser_download_url": "https://github.com/.../clipwave-win-x64-0.3.0.zip.sha256",
      "size": 100
    }
  ]
}
```

- `tag_name` é a versão (semver, com ou sem `v`).
- O asset preferido é `clipwave-win-x64-<versao>.zip`; sem ele, o primeiro `.zip`.
  O `ClipwaveSetup-<versao>.exe` (instalador Inno Setup) fica na mesma release para quem
  instala pela primeira vez; o auto-update continua usando o zip portátil.
- Verificação do pacote, em ordem: `digest: sha256:...` do asset; senão o asset
  `<zip>.sha256` (formato `sha256sum`); senão o app marca "sem verificação" e pede
  confirmação explícita antes de baixar.

## Publicando uma versão

1. Suba a versão em `src/Clipwave.App/Clipwave.App.csproj` (`<Version>0.3.0</Version>`).
   O instalador lê a versão de `installer/clipwave.iss` (`AppVersion`) - mantenha as duas iguais.
2. Rode `scripts/publish.ps1` (usa `scripts/env.ps1`; caches e saída nunca em C:).
   Gera `dist/clipwave-win-x64-<versao>.zip` e o `.sha256`.
3. Compile o instalador: `Cache\inno\ISCC.exe installer\clipwave.iss` →
   `dist/ClipwaveSetup-<versao>.exe` (entrada `%LOCALAPPDATA%\Clipwave`, por usuário, sem admin).
4. Crie a release no GitHub com a tag `v<versao>` e anexe os três arquivos:
   `gh release create v0.3.0 dist/ClipwaveSetup-0.3.0.exe dist/clipwave-win-x64-0.3.0.zip dist/clipwave-win-x64-0.3.0.zip.sha256 --title "Clipwave 0.3.0" --notes "..."`
5. Usuários com feed configurado recebem a oferta na próxima abertura (ou em
   "Verificar atualizações").

## Como o app atualiza

1. **Checagem** - no startup, em segundo plano, se `updates.autoCheck` e `feedUrl` estiverem
   configurados; ou manual nos Ajustes. Uma versão "ignorada" (`updates.skippedVersion`) só é
   escondida na checagem automática.
2. **Banner** - versão nova, notas em texto e botões Atualizar agora / Depois / Ignorar.
3. **Download** - streaming com porcentagem, MB baixados/total, velocidade e ETA; cancelável.
   Grava em `<dados>\cache\updates\<zip>.part` e só renomeia após validar tamanho e SHA-256.
4. **Extração** - `<dados>\cache\updates\staging-<versao>` com proteção contra zip-slip.
5. **Aplicação** - gera `apply-update.cmd` em `<dados>\cache\updates`: espera o PID atual
   encerrar, copia a staging sobre a pasta de instalação (`robocopy`), relança o
   `Clipwave.exe` e se autoexclui. O app fecha em seguida.

Antes de reiniciar, se o buffer de captura estiver ativo o app pede confirmação para não
perder o clipe em andamento. A contagem regressiva de 3 s pode ser cancelada.

## Limitações reais

- O auto-update só funciona em instalação **portable/gravável** (ex.: `D:\Apps\Clipwave`).
  O instalador padrão usa `%LOCALAPPDATA%\Clipwave`, que é gravável - se você mudar para
  `C:\Program Files`, o `robocopy` falha por permissão e o app mostra o erro antes de tentar.
- O pacote substitui a pasta inteira: não edite arquivos da instalação manualmente.
- Sem assinatura Authenticode do exe; a integridade do pacote depende do SHA-256 publicado.
