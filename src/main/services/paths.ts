import { mkdirSync } from 'node:fs'
import { join, resolve } from 'node:path'

export interface AppPaths {
  data: string
  clips: string
  thumbnails: string
  logs: string
  buffer: string
  settings: string
}

// shortcut: fixed D: default for this workstation; add a first-run folder picker before shipping broadly.
const DEFAULT_DATA_DIR = 'D:\\Clipwave'

let cached: AppPaths | null = null

/** Runtime data never lives on C:; override the root with CLIPWAVE_DATA_DIR. */
export function getPaths(): AppPaths {
  if (cached) return cached

  const data = resolve(process.env.CLIPWAVE_DATA_DIR ?? DEFAULT_DATA_DIR)
  if (/^c:/i.test(data)) {
    throw new Error(`Clipwave data must not live on C: (got ${data})`)
  }

  const paths: AppPaths = {
    data,
    clips: join(data, 'clips'),
    thumbnails: join(data, 'thumbnails'),
    logs: join(data, 'logs'),
    buffer: join(data, 'buffer'),
    settings: join(data, 'settings')
  }

  for (const dir of Object.values(paths)) {
    mkdirSync(dir, { recursive: true })
  }

  cached = paths
  return paths
}
