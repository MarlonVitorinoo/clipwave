import type { VIDEO_FORMATS } from './constants'

export type VideoFormat = (typeof VIDEO_FORMATS)[number]

/** Surface exposed to the renderer by the preload bridge. */
export interface WindowApi {
  platform: string
  versions: {
    electron: string
    chrome: string
    node: string
  }
}
