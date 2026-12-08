# Caches and TEMP stay off the system drive.
$env:npm_config_cache = 'D:\JapaFlowStudio\Cache\npm-cache'
$env:ELECTRON_CACHE = 'D:\JapaFlowStudio\Cache\electron'
# Electron's installer reads the lowercase var; ELECTRON_CACHE alone is not enough.
$env:electron_config_cache = 'D:\JapaFlowStudio\Cache\electron'
$env:ELECTRON_BUILDER_CACHE = 'D:\JapaFlowStudio\Cache\electron-builder'
$env:TEMP = 'D:\JapaFlowStudio\Temp'
$env:TMP = 'D:\JapaFlowStudio\Temp'

# npm.cmd avoids PowerShell execution-policy blocks on npm.ps1.
npm.cmd run build
exit $LASTEXITCODE
