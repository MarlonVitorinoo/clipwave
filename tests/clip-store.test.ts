import { existsSync, mkdirSync, rmSync, writeFileSync } from 'node:fs'
import { join } from 'node:path'
import { afterAll, beforeEach, describe, expect, it } from 'vitest'
import { ClipStore } from '../src/main/services/clip-store'

const root = join(process.cwd(), '.test-tmp', 'clip-store')
const clipsDir = join(root, 'clips')
const thumbnailsDir = join(root, 'thumbnails')
const indexFile = join(root, 'clips.json')
/** Local-time fixture so timestamp formatting is timezone independent. */
const BASE_TIME = new Date(2026, 11, 7, 23, 59, 58)

let clock = 0
let store: ClipStore

const bytes = (text: string): Uint8Array => new TextEncoder().encode(text)

function createStore(now?: () => Date): ClipStore {
  return new ClipStore({
    clipsDir,
    thumbnailsDir,
    indexFile,
    now: now ?? (() => new Date(BASE_TIME.getTime() + clock++ * 1000))
  })
}

beforeEach(() => {
  rmSync(root, { recursive: true, force: true })
  clock = 0
  store = createStore()
})

afterAll(() => {
  rmSync(root, { recursive: true, force: true })
})

describe('ClipStore naming', () => {
  it('slugifies accented and punctuated game names', async () => {
    const clip = await store.add({ game: 'Ação & Aventura!', trigger: 'manual', ext: 'mp4' }, bytes('video'))

    expect(clip.fileName).toBe('acao-aventura_2026-12-07_23-59-58_manual.mp4')
    expect(existsSync(join(clipsDir, clip.fileName))).toBe(true)
  })

  it('never lets path characters or a bad extension through', async () => {
    const clip = await store.add({ game: '../../<script>:"evil"|?*', ext: 'exe<script>' }, bytes('x'))

    expect(clip.fileName).toMatch(/^[a-z0-9-]+_\d{4}-\d{2}-\d{2}_\d{2}-\d{2}-\d{2}_manual\.mp4$/)
    expect(clip.fileName).not.toContain('..')
    expect(existsSync(join(clipsDir, clip.fileName))).toBe(true)
  })

  it('falls back to "clip" when the game name has no latin characters', async () => {
    const clip = await store.add({ game: '游戏之夜' }, bytes('x'))
    expect(clip.fileName.startsWith('clip_')).toBe(true)
  })

  it('dedupes file names within the same second', async () => {
    const fixed = createStore(() => BASE_TIME)
    const first = await fixed.add({ game: 'Same' }, bytes('a'))
    const second = await fixed.add({ game: 'Same' }, bytes('b'))
    const third = await fixed.add({ game: 'Same' }, bytes('c'))

    expect(first.fileName).toBe('same_2026-12-07_23-59-58_manual.mp4')
    expect(second.fileName).toBe('same_2026-12-07_23-59-58_manual-2.mp4')
    expect(third.fileName).toBe('same_2026-12-07_23-59-58_manual-3.mp4')
  })

  it('fills sensible metadata defaults', async () => {
    const clip = await store.add({ game: 'Hades' }, bytes('12345'))

    expect(clip.id).toMatch(/^[A-Za-z0-9_-]{12}$/)
    expect(clip.title).toBe('Hades clip')
    expect(clip.trigger).toBe('manual')
    expect(clip.favorite).toBe(false)
    expect(clip.tags).toEqual([])
    expect(clip.sizeBytes).toBe(5)
  })
})

describe('ClipStore library', () => {
  it('lists with filters, sorting and pagination', async () => {
    const valorant = await store.add(
      { game: 'Valorant', trigger: 'auto-event', eventType: 'ace', durationSec: 30 },
      bytes('aaaa')
    )
    const minecraft = await store.add({ game: 'Minecraft', durationSec: 5 }, bytes('aa'))
    const valorant2 = await store.add({ game: 'Valorant', durationSec: 90 }, bytes('aaaaaa'))

    expect(store.list().total).toBe(3)
    expect(store.list({ sort: 'newest' }).items.map((clip) => clip.id)).toEqual([
      valorant2.id,
      minecraft.id,
      valorant.id
    ])
    expect(store.list({ sort: 'oldest' }).items[0].id).toBe(valorant.id)
    expect(store.list({ sort: 'largest' }).items[0].id).toBe(valorant2.id)
    expect(store.list({ sort: 'longest' }).items.map((clip) => clip.id)).toEqual([
      valorant2.id,
      valorant.id,
      minecraft.id
    ])

    expect(store.list({ game: 'valorant', sort: 'newest' }).total).toBe(2)
    expect(store.list({ trigger: 'auto-event' }).items.map((clip) => clip.id)).toEqual([valorant.id])
    expect(store.list({ search: 'mine', sort: 'newest' }).items[0].id).toBe(minecraft.id)

    const page = store.list({ sort: 'newest', page: 2, pageSize: 2 })
    expect(page.total).toBe(3)
    expect(page.items).toHaveLength(1)
    expect(page.items[0].id).toBe(valorant.id)
  })

  it('updates editable fields and filters by them', async () => {
    const clip = await store.add({ game: 'Valorant' }, bytes('aaaa'))

    const updated = store.update(clip.id, { title: 'Ace Clutch', favorite: true, tags: ['ace', 'clutch'] })

    expect(updated.title).toBe('Ace Clutch')
    expect(store.list({ favorite: true, sort: 'newest' }).total).toBe(1)
    expect(store.list({ tag: 'clutch', sort: 'newest' }).items[0].id).toBe(clip.id)
    expect(store.get(clip.id)?.tags).toEqual(['ace', 'clutch'])
  })

  it('deletes the clip file, the thumbnail and the index entry', async () => {
    const clip = await store.add({ game: 'Valorant' }, bytes('aaaa'))
    const thumbnailFile = `${clip.id}.png`
    writeFileSync(join(thumbnailsDir, thumbnailFile), 'png')
    store.update(clip.id, { thumbnailFile })

    const clipPath = store.getFilePath(clip.id)!
    expect(existsSync(clipPath)).toBe(true)

    expect(await store.delete(clip.id)).toBe(true)
    expect(existsSync(clipPath)).toBe(false)
    expect(existsSync(join(thumbnailsDir, thumbnailFile))).toBe(false)
    expect(store.get(clip.id)).toBeUndefined()
    expect(store.list().total).toBe(0)
    expect(await store.delete(clip.id)).toBe(false)
  })

  it('persists the index across instances', async () => {
    const clip = await store.add({ game: 'Hades' }, bytes('x'))
    const reopened = createStore()
    expect(reopened.get(clip.id)?.fileName).toBe(clip.fileName)
  })
})
