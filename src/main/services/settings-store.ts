import { existsSync, mkdirSync, readFileSync, renameSync, writeFileSync } from 'node:fs'
import { dirname, join } from 'node:path'
import { z } from 'zod'
import { BUFFER_SECONDS_MAX, BUFFER_SECONDS_MIN, DEFAULT_BUFFER_SECONDS, DEFAULT_HOTKEYS, EVENT_API_PORT } from '@shared/constants'
import type { AppSettings, SettingsPatch } from '@shared/types'

/** Fallback values used on first run, after a reset, or when the file is corrupt. */
export const DEFAULT_SETTINGS: AppSettings = {
  capture: { fps: 60, bitrateMbps: 12, resolution: '1080p', codec: 'auto' },
  audio: { micEnabled: true, micVolume: 100, gameVolume: 100, separateTracks: false },
  replay: { bufferSeconds: DEFAULT_BUFFER_SECONDS },
  autoClip: {
    enabled: false,
    audioSpike: true,
    sceneChange: false,
    eventApi: true,
    sensitivity: 5,
    cooldownSec: 15
  },
  storage: { clipsDir: '' },
  hotkeys: { ...DEFAULT_HOTKEYS },
  ui: { language: 'pt-BR', startMinimized: false },
  privacy: { eventApiPort: EVENT_API_PORT }
}

export const settingsSchema = z.object({
  capture: z.object({
    sourceId: z.string().max(200).optional(),
    sourceName: z.string().max(200).optional(),
    fps: z.union([z.literal(30), z.literal(60), z.literal(120), z.literal(144)]),
    bitrateMbps: z.number().int().min(1).max(200),
    resolution: z.enum(['native', '1080p', '1440p', '4k']),
    codec: z.enum(['auto', 'h264', 'vp9'])
  }),
  audio: z.object({
    micDeviceId: z.string().max(200).optional(),
    micEnabled: z.boolean(),
    micVolume: z.number().int().min(0).max(100),
    gameVolume: z.number().int().min(0).max(100),
    separateTracks: z.boolean()
  }),
  replay: z.object({
    bufferSeconds: z.number().int().min(BUFFER_SECONDS_MIN).max(BUFFER_SECONDS_MAX)
  }),
  autoClip: z.object({
    enabled: z.boolean(),
    audioSpike: z.boolean(),
    sceneChange: z.boolean(),
    eventApi: z.boolean(),
    sensitivity: z.number().int().min(1).max(10),
    cooldownSec: z.number().int().min(0).max(3600)
  }),
  storage: z.object({ clipsDir: z.string().max(1000) }),
  hotkeys: z.object({
    saveClip: z.string().max(50),
    toggleBuffer: z.string().max(50),
    toggleAutoClip: z.string().max(50)
  }),
  ui: z.object({ language: z.enum(['pt-BR', 'en']), startMinimized: z.boolean() }),
  privacy: z.object({
    eventApiPort: z.number().int().min(1024).max(65535),
    eventApiToken: z.string().max(200).optional()
  })
}) satisfies z.ZodType<AppSettings>

/** Validates a partial update; unknown keys and out-of-range values are rejected. */
export const settingsPatchSchema = settingsSchema.deepPartial()

function isPlainObject(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null && !Array.isArray(value)
}

/** Recursively merges `patch` over `base`; arrays and primitives replace whole values. */
export function deepMerge<T>(base: T, patch: unknown): T {
  if (!isPlainObject(base) || !isPlainObject(patch)) return (patch === undefined ? base : patch) as T
  const merged: Record<string, unknown> = { ...base }
  for (const [key, value] of Object.entries(patch)) {
    if (value === undefined) continue
    merged[key] = isPlainObject(value) ? deepMerge(merged[key], value) : value
  }
  return merged as T
}

export interface SettingsStoreOptions {
  dir: string
  onChange?: (settings: AppSettings) => void
}

/**
 * JSON-backed settings at `<dir>/settings.json`.
 * Writes are atomic (tmp file + rename) so a crash never leaves a half-written file.
 */
export class SettingsStore {
  readonly file: string
  private settings: AppSettings
  private readonly onChange?: (settings: AppSettings) => void

  constructor({ dir, onChange }: SettingsStoreOptions) {
    this.file = join(dir, 'settings.json')
    this.onChange = onChange
    this.settings = this.load()
  }

  get(): AppSettings {
    return structuredClone(this.settings)
  }

  patch(patch: SettingsPatch): AppSettings {
    const parsed = settingsPatchSchema.parse(patch)
    return this.commit(settingsSchema.parse(deepMerge(this.settings, parsed)))
  }

  reset(): AppSettings {
    return this.commit(structuredClone(DEFAULT_SETTINGS))
  }

  private load(): AppSettings {
    try {
      if (!existsSync(this.file)) return structuredClone(DEFAULT_SETTINGS)
      const raw: unknown = JSON.parse(readFileSync(this.file, 'utf8'))
      return settingsSchema.parse(deepMerge(DEFAULT_SETTINGS, raw))
    } catch {
      console.warn(`[settings] unreadable settings file at ${this.file}; using defaults`)
      return structuredClone(DEFAULT_SETTINGS)
    }
  }

  private commit(next: AppSettings): AppSettings {
    mkdirSync(dirname(this.file), { recursive: true })
    const tmp = `${this.file}.tmp`
    writeFileSync(tmp, JSON.stringify(next, null, 2))
    renameSync(tmp, this.file)
    this.settings = next
    this.onChange?.(this.get())
    return this.get()
  }
}
