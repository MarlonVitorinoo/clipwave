import { existsSync } from 'node:fs'
import { join } from 'node:path'
import { app, Menu, nativeImage, Tray } from 'electron'
import { APP_NAME } from '@shared/constants'

export interface TrayActions {
  open: () => void
  saveClip: () => void
  toggleBuffer: () => void
  toggleAutoClip: () => void
  quit: () => void
}

export interface TrayState {
  bufferOn: boolean
  autoClipOn: boolean
}

export interface TrayController {
  tray: Tray
  update: (state: TrayState) => void
  destroy: () => void
}

export function createTray(actions: TrayActions, state: TrayState): TrayController {
  const iconPath = app.isPackaged
    ? join(process.resourcesPath, 'tray.png')
    : join(app.getAppPath(), 'resources', 'tray.png')
  // No tray asset shipped yet: an empty image keeps the tray functional instead of crashing.
  const icon = existsSync(iconPath) ? nativeImage.createFromPath(iconPath) : nativeImage.createEmpty()

  const tray = new Tray(icon)
  tray.setToolTip(APP_NAME)

  const update = (next: TrayState): void => {
    tray.setContextMenu(
      Menu.buildFromTemplate([
        { label: `Abrir ${APP_NAME}`, click: actions.open },
        { type: 'separator' },
        { label: 'Salvar clipe', click: actions.saveClip },
        { label: 'Replay buffer', type: 'checkbox', checked: next.bufferOn, click: actions.toggleBuffer },
        { label: 'Auto-clip', type: 'checkbox', checked: next.autoClipOn, click: actions.toggleAutoClip },
        { type: 'separator' },
        { label: 'Sair', click: actions.quit }
      ])
    )
  }

  update(state)
  tray.on('click', actions.open)

  return {
    tray,
    update,
    destroy: () => tray.destroy()
  }
}
