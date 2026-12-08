import type { AppSettings, BufferState, GameEvent, HotkeyAction, HotkeyConflict } from './types'

/** Every IPC channel used between main, preload and renderer. */
export const IPC_CHANNELS = {
  // request/response (ipcRenderer.invoke)
  SETTINGS_GET: 'settings:get',
  SETTINGS_SET: 'settings:set',
  SETTINGS_RESET: 'settings:reset',
  CLIPS_LIST: 'clips:list',
  CLIPS_GET: 'clips:get',
  CLIPS_SAVE: 'clips:save',
  CLIPS_UPDATE: 'clips:update',
  CLIPS_DELETE: 'clips:delete',
  CLIPS_REVEAL: 'clips:reveal',
  CLIPS_OPEN: 'clips:open',
  CLIPS_EXPORT: 'clips:export',
  CAPTURE_SOURCES: 'capture:sources',
  SYSTEM_INFO: 'system:info',
  SYSTEM_OPEN_EXTERNAL: 'system:openExternal',

  // main -> renderer pushes (ipcRenderer.on)
  SETTINGS_CHANGED: 'settings:subscribe',
  GAME_EVENT: 'famevents:subscribe',
  HOTKEY_TRIGGERED: 'hotkey:triggered',
  HOTKEY_CONFLICT: 'hotkey:conflict',
  BUFFER_STATE: 'buffer:state'
} as const

export type IpcChannel = (typeof IPC_CHANNELS)[keyof typeof IPC_CHANNELS]

/** Payload of each main -> renderer push channel. */
export interface IpcPushPayloads {
  [IPC_CHANNELS.SETTINGS_CHANGED]: AppSettings
  [IPC_CHANNELS.GAME_EVENT]: GameEvent
  [IPC_CHANNELS.HOTKEY_TRIGGERED]: HotkeyAction
  [IPC_CHANNELS.HOTKEY_CONFLICT]: HotkeyConflict
  [IPC_CHANNELS.BUFFER_STATE]: BufferState
}

export type PushChannel = keyof IpcPushPayloads
