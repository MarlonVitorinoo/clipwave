import type { FPS_OPTIONS, RESOLUTION_OPTIONS, VIDEO_FORMATS } from './constants'

export type VideoFormat = (typeof VIDEO_FORMATS)[number]
export type Fps = (typeof FPS_OPTIONS)[number]
export type Resolution = (typeof RESOLUTION_OPTIONS)[number]
export type CaptureCodec = 'auto' | 'h264' | 'vp9'

export type ClipTrigger = 'manual' | 'auto-audio' | 'auto-scene' | 'auto-event'

export interface ClipMeta {
  /** nanoid-style identifier; also the stem of the generated thumbnail. */
  id: string
  /** File name inside the clips directory (never a full path). */
  fileName: string
  title: string
  game?: string
  trigger: ClipTrigger
  /** Game event subtype, e.g. "kill", "ace", "goal". */
  eventType?: string
  /** ISO 8601 timestamp. */
  createdAt: string
  durationSec?: number
  sizeBytes: number
  favorite: boolean
  tags: string[]
  /** File name inside the thumbnails directory. */
  thumbnailFile?: string
  /** Capture source label at recording time. */
  sourceName?: string
  /** Number of audio tracks muxed into the file. */
  audioTracks?: number
}

export type ClipSort = 'newest' | 'oldest' | 'largest' | 'longest'

export interface ClipFilter {
  /** Matches title, game, tags, file name and source name. */
  search?: string
  game?: string
  favorite?: boolean
  trigger?: ClipTrigger
  tag?: string
  sort: ClipSort
  page?: number
  pageSize?: number
}

export interface ClipListPage {
  items: ClipMeta[]
  total: number
  page: number
  pageSize: number
}

/** Fields a renderer (or an auto-clip rule) may set when saving a clip. */
export interface ClipDraftMeta {
  title?: string
  game?: string
  trigger?: ClipTrigger
  eventType?: string
  durationSec?: number
  sourceName?: string
  audioTracks?: number
}

export interface SaveClipRequest {
  meta: ClipDraftMeta
  /** Encoded media bytes (structured-cloned over IPC). */
  data: ArrayBuffer
}

/** Fields editable after a clip exists. */
export type ClipUpdate = Partial<
  Pick<
    ClipMeta,
    'title' | 'game' | 'favorite' | 'tags' | 'trigger' | 'eventType' | 'durationSec' | 'thumbnailFile'
  >
>

/** Mirrors what desktopCapturer returns, without leaking Electron types into shared code. */
export interface CaptureSource {
  id: string
  name: string
  /** data:image/png;base64 preview of the source. */
  thumbnailDataUrl?: string
  kind: 'window' | 'screen'
}

/** A named capture configuration (resolution + fps + bitrate). */
export interface VideoPreset {
  id: string
  label: string
  resolution: Exclude<Resolution, 'native'>
  fps: Fps
  bitrateMbps: number
}

export interface CaptureSettings {
  sourceId?: string
  sourceName?: string
  fps: Fps
  bitrateMbps: number
  resolution: Resolution
  codec: CaptureCodec
}

export interface AudioSettings {
  micDeviceId?: string
  micEnabled: boolean
  /** 0-100. */
  micVolume: number
  /** 0-100. */
  gameVolume: number
  /** Record microphone and game audio as separate tracks. */
  separateTracks: boolean
}

export interface ReplaySettings {
  /** Length of the rolling replay buffer, in seconds. */
  bufferSeconds: number
}

export interface AutoClipSettings {
  enabled: boolean
  audioSpike: boolean
  sceneChange: boolean
  /** Accept events from the local HTTP API. */
  eventApi: boolean
  /** 1-10. */
  sensitivity: number
  cooldownSec: number
}

export interface StorageSettings {
  /** Empty string means the app default (paths.clips). */
  clipsDir: string
}

export interface HotkeySettings {
  saveClip: string
  toggleBuffer: string
  toggleAutoClip: string
}

export interface UiSettings {
  language: 'pt-BR' | 'en'
  startMinimized: boolean
}

export interface PrivacySettings {
  eventApiPort: number
  /** When set, the event API requires `Authorization: Bearer <token>`. */
  eventApiToken?: string
}

export interface AppSettings {
  capture: CaptureSettings
  audio: AudioSettings
  replay: ReplaySettings
  autoClip: AutoClipSettings
  storage: StorageSettings
  hotkeys: HotkeySettings
  ui: UiSettings
  privacy: PrivacySettings
}

/** One-level partial: every settings section is flat. */
export type SettingsPatch = { [K in keyof AppSettings]?: Partial<AppSettings[K]> }

export interface GameEvent {
  game?: string
  /** Event kind, e.g. "kill", "ace", "goal", "victory". */
  type: string
  detail?: string
  /** ISO 8601 timestamp, stamped by the app when the event arrives. */
  ts: string
}

export type HotkeyAction = 'saveClip' | 'toggleBuffer' | 'toggleAutoClip'

export interface HotkeyConflict {
  action: HotkeyAction
  accelerator: string
}

export interface BufferState {
  active: boolean
  bufferSeconds: number
}

export interface SystemInfo {
  app: { name: string; version: string }
  platform: string
  arch: string
  versions: { electron: string; chrome: string; node: string }
  paths: {
    data: string
    clips: string
    thumbnails: string
    logs: string
    settings: string
    buffer: string
  }
}

/**
 * Outcome of an IPC operation. Errors never cross the IPC boundary as exceptions,
 * so the renderer always receives a value it can branch on.
 */
export type Resultado<T = void> = { ok: true; data: T } | { ok: false; error: string }

export type Unsubscribe = () => void

/** Surface exposed to the renderer by the preload bridge (window.api). */
export interface WindowApi {
  platform: string
  versions: {
    electron: string
    chrome: string
    node: string
  }
  settings: {
    get(): Promise<Resultado<AppSettings>>
    patch(patch: SettingsPatch): Promise<Resultado<AppSettings>>
    reset(): Promise<Resultado<AppSettings>>
    /** Subscribes to `settings:subscribe`; returns the unsubscribe function. */
    onChanged(cb: (settings: AppSettings) => void): Unsubscribe
  }
  clips: {
    list(filter?: Partial<ClipFilter>): Promise<Resultado<ClipListPage>>
    get(id: string): Promise<Resultado<ClipMeta>>
    save(request: SaveClipRequest): Promise<Resultado<ClipMeta>>
    update(id: string, patch: ClipUpdate): Promise<Resultado<ClipMeta>>
    /** Deletes the clip file, its thumbnail and the index entry. */
    delete(id: string): Promise<Resultado<{ id: string }>>
    /** Shows the clip file in the OS file manager. */
    reveal(id: string): Promise<Resultado<{ id: string }>>
    /** Opens the clip with the system default player. */
    open(id: string): Promise<Resultado<{ id: string }>>
    /** Asks for a destination and copies the clip there; path is null when cancelled. */
    export(id: string): Promise<Resultado<{ path: string | null }>>
  }
  capture: {
    sources(): Promise<Resultado<CaptureSource[]>>
  }
  system: {
    info(): Promise<Resultado<SystemInfo>>
    openExternal(url: string): Promise<Resultado<{ url: string }>>
  }
  events: {
    onGameEvent(cb: (event: GameEvent) => void): Unsubscribe
    onHotkey(cb: (action: HotkeyAction) => void): Unsubscribe
    onHotkeyConflict(cb: (conflict: HotkeyConflict) => void): Unsubscribe
    onBufferState(cb: (state: BufferState) => void): Unsubscribe
  }
}
