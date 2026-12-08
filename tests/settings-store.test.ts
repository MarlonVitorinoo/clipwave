import { existsSync, mkdirSync, rmSync, writeFileSync } from 'node:fs'
import { join } from 'node:path'
import { afterAll, beforeEach, describe, expect, it } from 'vitest'
import { DEFAULT_SETTINGS, SettingsStore } from '../src/main/services/settings-store'
import type { AppSettings, SettingsPatch } from '../src/shared/types'

const root = join(process.cwd(), '.test-tmp', 'settings-store')

function createStore(onChange?: (settings: AppSettings) => void): SettingsStore {
  return new SettingsStore({ dir: root, onChange })
}

beforeEach(() => {
  rmSync(root, { recursive: true, force: true })
  mkdirSync(root, { recursive: true })
})

afterAll(() => {
  rmSync(root, { recursive: true, force: true })
})

describe('SettingsStore', () => {
  it('starts from the defaults when no file exists', () => {
    expect(createStore().get()).toEqual(DEFAULT_SETTINGS)
  })

  it('merges a partial patch, persists it and notifies', () => {
    const changes: AppSettings[] = []
    const store = createStore((settings) => changes.push(settings))

    const next = store.patch({ capture: { fps: 120 } })

    expect(next.capture.fps).toBe(120)
    expect(next.capture.bitrateMbps).toBe(DEFAULT_SETTINGS.capture.bitrateMbps)
    expect(next.audio).toEqual(DEFAULT_SETTINGS.audio)
    expect(changes).toHaveLength(1)

    const reopened = createStore()
    expect(reopened.get().capture.fps).toBe(120)
  })

  it('resets back to the defaults', () => {
    const store = createStore()
    store.patch({ ui: { language: 'en' }, replay: { bufferSeconds: 30 } })

    expect(store.reset()).toEqual(DEFAULT_SETTINGS)
    expect(createStore().get()).toEqual(DEFAULT_SETTINGS)
  })

  it('rejects invalid values and keeps the current state', () => {
    const store = createStore()

    expect(() => store.patch({ capture: { fps: 45 } } as unknown as SettingsPatch)).toThrow()
    expect(() => store.patch({ replay: { bufferSeconds: 5 } })).toThrow()
    expect(() => store.patch({ privacy: { eventApiPort: 'abc' } } as unknown as SettingsPatch)).toThrow()

    expect(store.get()).toEqual(DEFAULT_SETTINGS)
  })

  it('falls back to defaults when the file is corrupt', () => {
    writeFileSync(join(root, 'settings.json'), '{ not json')
    expect(createStore().get()).toEqual(DEFAULT_SETTINGS)
  })

  it('writes atomically without leaving temp files behind', () => {
    const store = createStore()
    store.patch({ audio: { gameVolume: 50 } })

    expect(existsSync(join(root, 'settings.json'))).toBe(true)
    expect(existsSync(join(root, 'settings.json.tmp'))).toBe(false)
  })
})
