import { join } from 'node:path'
import { app, BrowserWindow, shell } from 'electron'
import { APP_NAME } from '@shared/constants'

let mainWindow: BrowserWindow | null = null
let quitting = false

/** Tells the window whether `close` should really close or just hide to the tray. */
export function setQuitting(value: boolean): void {
  quitting = value
}

export function getMainWindow(): BrowserWindow | null {
  return mainWindow && !mainWindow.isDestroyed() ? mainWindow : null
}

export function showMainWindow(): void {
  const window = getMainWindow()
  if (!window) return
  if (window.isMinimized()) window.restore()
  window.show()
  window.focus()
}

export interface MainWindowOptions {
  startMinimized?: boolean
}

export function createMainWindow({ startMinimized = false }: MainWindowOptions = {}): BrowserWindow {
  const existing = getMainWindow()
  if (existing) {
    showMainWindow()
    return existing
  }

  const window = new BrowserWindow({
    width: 1440,
    height: 900,
    minWidth: 1100,
    minHeight: 700,
    show: false,
    title: APP_NAME,
    backgroundColor: '#08090F',
    autoHideMenuBar: true,
    webPreferences: {
      preload: join(__dirname, '../preload/index.js')
    }
  })
  mainWindow = window

  window.on('ready-to-show', () => {
    if (!startMinimized) window.show()
  })

  // Close-to-tray: hide the window unless the app is really quitting.
  window.on('close', (event) => {
    if (quitting) return
    event.preventDefault()
    window.hide()
  })

  window.on('closed', () => {
    if (mainWindow === window) mainWindow = null
  })

  window.webContents.setWindowOpenHandler(({ url }) => {
    void shell.openExternal(url)
    return { action: 'deny' }
  })

  if (!app.isPackaged && process.env.ELECTRON_RENDERER_URL) {
    void window.loadURL(process.env.ELECTRON_RENDERER_URL)
  } else {
    void window.loadFile(join(__dirname, '../renderer/index.html'))
  }

  return window
}
