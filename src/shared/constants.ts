export const APP_NAME = 'Clipwave'
export const APP_VERSION = '0.1.0'
export const PRODUCT_TAGLINE = 'Capture the wave.'

/** Local HTTP API used by game integrations to report events. */
export const EVENT_API_PORT = 47100

export const VIDEO_FORMATS = ['mp4', 'mkv', 'webm'] as const

/** Hard cap for the on-disk replay buffer. */
export const MAX_BUFFER_BYTES = 2 * 1024 * 1024 * 1024 // 2 GB

/** Cap for one clip transferred over IPC (an ArrayBuffer cannot grow past this anyway). */
export const MAX_CLIP_BYTES = 2 * 1024 * 1024 * 1024 // 2 GB

export const DEFAULT_BUFFER_SECONDS = 120
export const BUFFER_SECONDS_MIN = 15
export const BUFFER_SECONDS_MAX = 600

export const FPS_OPTIONS = [30, 60, 120, 144] as const
export const RESOLUTION_OPTIONS = ['native', '1080p', '1440p', '4k'] as const

/** Target video bitrate (Mbps) per capture resolution and frame rate. */
export const BITRATE_PRESETS = {
  '1080p': { 30: 8, 60: 12, 120: 20, 144: 24 },
  '1440p': { 30: 12, 60: 20, 120: 32, 144: 38 },
  '4k': { 30: 25, 60: 40, 120: 60, 144: 70 }
} as const

/** Container extension for each capture codec. */
export const CODEC_EXTENSIONS = {
  auto: 'mp4',
  h264: 'mp4',
  vp9: 'webm'
} as const

export const DEFAULT_HOTKEYS = {
  saveClip: 'F8',
  toggleBuffer: 'F9',
  toggleAutoClip: 'F10'
} as const

/** Requests to the local event API are tiny; anything larger is rejected. */
export const MAX_EVENT_BODY_BYTES = 64 * 1024
