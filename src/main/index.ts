import { join } from 'node:path'
import { app } from 'electron'
import { APP_NAME } from '@shared/constants'
import { IPC_CHANNELS } from '@shared/ipc-channels'
import type { AppSettings, BufferState } from '@shared/types'
import { registerIpcHandlers } from './ipc'
import { ClipStore } from './services/clip-store'
import { EventServer } from './services/event-server'
import { Ffmpeg } from './services/ffmpeg'
import { createLogger } from './services/logger'
import { getPaths } from './services/paths'
import { SettingsStore } from './services/settings-store'
import { registerShortcuts, unregisterShortcuts } from './services/shortcuts'
import { createTray } from './services/tray'
import type { TrayController } from './services/tray'
import { createMainWindow, getMainWindow, setQuitting, showMainWindow } from './services/window'

const logger = createLogger('main')
const APP_ID = 'studio.japaflow.clipwave'
const paths = getPaths()

// Chromium would otherwise put its profile and caches under %APPDATA% on C:.
app.setPath('userData', join(paths.data, 'userData'))
app.setPath('crashDumps', join(paths.logs, 'crash-dumps'))

/** Set during bootstrap; releases ffmpeg, the event API, hotkeys and the tray on quit. */
let cleanup = (): void => {}

if (!app.requestSingleInstanceLock()) {
  app.quit()
} else {
  app.setAppUserModelId(APP_ID)

  app.on('second-instance', () => showMainWindow())

  app.whenReady().then(bootstrap).catch((error: unknown) => {
    logger.error(`startup failed: ${error instanceof Error ? (error.stack ?? error.message) : String(error)}`)
    app.quit()
  })

  app.on('before-quit', () => {
    setQuitting(true)
    cleanup()
  })

  app.on('window-all-closed', () => {
    if (process.platform !== 'darwin') app.quit()
  })

  app.on('activate', () => {
    if (getMainWindow()) showMainWindow()
    else createMainWindow()
  })
}

async function bootstrap(): Promise<void> {
  logger.info(`${APP_NAME} ${app.getVersion()} starting on ${process.platform} (data: ${paths.data})`)

  const bufferState: BufferState = { active: false, bufferSeconds: 120 }
  let tray: TrayController | null = null
  let eventServer: EventServer | null = null

  function send(channel: string, payload: unknown): void {
    const window = getMainWindow()
    if (window && !window.isDestroyed()) window.webContents.send(channel, payload)
  }

  const settings = new SettingsStore({
    dir: paths.settings,
    onChange: (next) => {
      bufferState.bufferSeconds = next.replay.bufferSeconds
      send(IPC_CHANNELS.SETTINGS_CHANGED, next)
      registerHotkeys(next)
      void syncEventServer(next)
      tray?.update({ bufferOn: bufferState.active, autoClipOn: next.autoClip.enabled })
    }
  })
  bufferState.bufferSeconds = settings.get().replay.bufferSeconds

  const clips = new ClipStore({
    clipsDir: paths.clips,
    thumbnailsDir: paths.thumbnails,
    indexFile: join(paths.data, 'clips.json')
  })
  const ffmpeg = new Ffmpeg()

  function registerHotkeys(next: AppSettings): void {
    const conflicts = registerShortcuts(next.hotkeys, {
      saveClip: () => send(IPC_CHANNELS.HOTKEY_TRIGGERED, 'saveClip'),
      toggleBuffer,
      toggleAutoClip
    })
    for (const conflict of conflicts) {
      logger.warn(`hotkey ${conflict.accelerator} for ${conflict.action} is already in use`)
      send(IPC_CHANNELS.HOTKEY_CONFLICT, conflict)
    }
  }

  async function syncEventServer(next: AppSettings): Promise<void> {
    if (!next.autoClip.eventApi) {
      await eventServer?.stop()
      eventServer = null
      return
    }

    const { eventApiPort: port, eventApiToken: token } = next.privacy
    if (eventServer && eventServer.port === port && eventServer.token === token) return

    await eventServer?.stop()
    const server = new EventServer({
      port,
      token,
      onEvent: (event) => send(IPC_CHANNELS.GAME_EVENT, event)
    })
    try {
      await server.start()
      eventServer = server
      logger.info(`Event API listening on 127.0.0.1:${server.port}`)
    } catch (error) {
      logger.error(`Event API failed to start: ${error instanceof Error ? error.message : String(error)}`)
      eventServer = null
    }
  }

  function toggleBuffer(): void {
    bufferState.active = !bufferState.active
    send(IPC_CHANNELS.BUFFER_STATE, { ...bufferState })
    tray?.update({ bufferOn: bufferState.active, autoClipOn: settings.get().autoClip.enabled })
  }

  function toggleAutoClip(): void {
    settings.patch({ autoClip: { enabled: !settings.get().autoClip.enabled } })
  }

  registerIpcHandlers({ settings, clips, ffmpeg, paths, logger })

  const window = createMainWindow({ startMinimized: settings.get().ui.startMinimized })
  window.webContents.on('did-finish-load', () => {
    // Buffer state is push-only, so replay it after each (re)load.
    send(IPC_CHANNELS.BUFFER_STATE, { ...bufferState })
  })

  tray = createTray(
    {
      open: showMainWindow,
      saveClip: () => send(IPC_CHANNELS.HOTKEY_TRIGGERED, 'saveClip'),
      toggleBuffer,
      toggleAutoClip,
      quit: () => app.quit()
    },
    { bufferOn: bufferState.active, autoClipOn: settings.get().autoClip.enabled }
  )

  registerHotkeys(settings.get())
  await syncEventServer(settings.get())

  cleanup = (): void => {
    unregisterShortcuts()
    tray?.destroy()
    tray = null
    ffmpeg.dispose()
    void eventServer?.stop()
    eventServer = null
  }
}
