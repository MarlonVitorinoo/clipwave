import { contextBridge, ipcRenderer } from 'electron'
import type { IpcRendererEvent } from 'electron'
import { IPC_CHANNELS } from '@shared/ipc-channels'
import type {
  AppSettings,
  BufferState,
  CaptureSource,
  ClipFilter,
  ClipListPage,
  ClipMeta,
  ClipUpdate,
  GameEvent,
  HotkeyAction,
  HotkeyConflict,
  Resultado,
  SaveClipRequest,
  SettingsPatch,
  SystemInfo,
  WindowApi
} from '@shared/types'

function invoke<T>(channel: string, payload?: unknown): Promise<T> {
  return ipcRenderer.invoke(channel, payload) as Promise<T>
}

function subscribe<T>(channel: string, callback: (payload: T) => void): () => void {
  const listener = (_event: IpcRendererEvent, payload: T): void => callback(payload)
  ipcRenderer.on(channel, listener)
  return () => {
    ipcRenderer.removeListener(channel, listener)
  }
}

const api: WindowApi = {
  platform: process.platform,
  versions: {
    electron: process.versions.electron,
    chrome: process.versions.chrome,
    node: process.versions.node
  },
  settings: {
    get: () => invoke<Resultado<AppSettings>>(IPC_CHANNELS.SETTINGS_GET),
    patch: (patch: SettingsPatch) => invoke<Resultado<AppSettings>>(IPC_CHANNELS.SETTINGS_SET, patch),
    reset: () => invoke<Resultado<AppSettings>>(IPC_CHANNELS.SETTINGS_RESET),
    onChanged: (callback) => subscribe<AppSettings>(IPC_CHANNELS.SETTINGS_CHANGED, callback)
  },
  clips: {
    list: (filter?: Partial<ClipFilter>) => invoke<Resultado<ClipListPage>>(IPC_CHANNELS.CLIPS_LIST, filter),
    get: (id: string) => invoke<Resultado<ClipMeta>>(IPC_CHANNELS.CLIPS_GET, id),
    save: (request: SaveClipRequest) => invoke<Resultado<ClipMeta>>(IPC_CHANNELS.CLIPS_SAVE, request),
    update: (id: string, patch: ClipUpdate) => invoke<Resultado<ClipMeta>>(IPC_CHANNELS.CLIPS_UPDATE, { id, patch }),
    delete: (id: string) => invoke<Resultado<{ id: string }>>(IPC_CHANNELS.CLIPS_DELETE, id),
    reveal: (id: string) => invoke<Resultado<{ id: string }>>(IPC_CHANNELS.CLIPS_REVEAL, id),
    open: (id: string) => invoke<Resultado<{ id: string }>>(IPC_CHANNELS.CLIPS_OPEN, id),
    export: (id: string) => invoke<Resultado<{ path: string | null }>>(IPC_CHANNELS.CLIPS_EXPORT, id)
  },
  capture: {
    sources: () => invoke<Resultado<CaptureSource[]>>(IPC_CHANNELS.CAPTURE_SOURCES)
  },
  system: {
    info: () => invoke<Resultado<SystemInfo>>(IPC_CHANNELS.SYSTEM_INFO),
    openExternal: (url: string) => invoke<Resultado<{ url: string }>>(IPC_CHANNELS.SYSTEM_OPEN_EXTERNAL, url)
  },
  events: {
    onGameEvent: (callback) => subscribe<GameEvent>(IPC_CHANNELS.GAME_EVENT, callback),
    onHotkey: (callback) => subscribe<HotkeyAction>(IPC_CHANNELS.HOTKEY_TRIGGERED, callback),
    onHotkeyConflict: (callback) => subscribe<HotkeyConflict>(IPC_CHANNELS.HOTKEY_CONFLICT, callback),
    onBufferState: (callback) => subscribe<BufferState>(IPC_CHANNELS.BUFFER_STATE, callback)
  }
}

contextBridge.exposeInMainWorld('api', api)
