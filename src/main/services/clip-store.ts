import { randomBytes } from 'node:crypto'
import { existsSync, mkdirSync, readFileSync, renameSync, writeFileSync } from 'node:fs'
import { unlink, writeFile, rename } from 'node:fs/promises'
import { dirname, join } from 'node:path'
import { z } from 'zod'
import type { ClipDraftMeta, ClipFilter, ClipListPage, ClipMeta, ClipTrigger, ClipUpdate } from '@shared/types'

export const MAX_CLIP_PAGE_SIZE = 200
const DEFAULT_PAGE_SIZE = 50

/** nanoid-style id: 12 url-safe characters. */
function newId(): string {
  return randomBytes(9).toString('base64url')
}

/**
 * Turns arbitrary text (game names, titles) into a Windows-safe file stem.
 * Accents are transliterated; everything that is not [a-z0-9] becomes a dash.
 */
export function slugify(input: string): string {
  const slug = input
    .normalize('NFD')
    .replace(/[\u0300-\u036f]/g, '')
    .toLowerCase()
    .replace(/[^a-z0-9]+/g, '-')
    .replace(/^-+|-+$/g, '')
    .slice(0, 40)
    .replace(/-+$/g, '')
  return slug || 'clip'
}

/** `yyyy-mm-dd_hh-mm-ss` in local time. */
function formatTimestamp(date: Date): string {
  const pad = (value: number): string => String(value).padStart(2, '0')
  return (
    `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}` +
    `_${pad(date.getHours())}-${pad(date.getMinutes())}-${pad(date.getSeconds())}`
  )
}

function sanitizeExt(ext?: string): string {
  const clean = ext?.toLowerCase().replace(/[^a-z0-9]/g, '')
  return clean && clean.length <= 5 ? clean : 'mp4'
}

const safeFileName = z
  .string()
  .min(1)
  .max(255)
  .regex(/^[^\\/:*?"<>|]+$/, 'unsafe file name')

const clipMetaSchema = z.object({
  id: z.string().min(1).max(64),
  fileName: safeFileName,
  title: z.string(),
  game: z.string().optional(),
  trigger: z.enum(['manual', 'auto-audio', 'auto-scene', 'auto-event']),
  eventType: z.string().optional(),
  createdAt: z.string(),
  durationSec: z.number().optional(),
  sizeBytes: z.number(),
  favorite: z.boolean(),
  tags: z.array(z.string()),
  thumbnailFile: safeFileName.optional(),
  sourceName: z.string().optional(),
  audioTracks: z.number().optional()
}) satisfies z.ZodType<ClipMeta>

const clipIndexSchema = z.object({
  version: z.literal(1),
  clips: z.array(clipMetaSchema)
})

export interface ClipStoreOptions {
  /** Where encoded clip files live. */
  clipsDir: string
  /** Where generated thumbnails live. */
  thumbnailsDir: string
  /** JSON index, normally `<data>/clips.json`. */
  indexFile: string
  /** Injectable clock for deterministic naming in tests. */
  now?: () => Date
}

export interface ClipDraft extends ClipDraftMeta {
  /** Container extension without the dot; defaults to mp4. */
  ext?: string
}

/**
 * JSON-indexed clip library. The index is the source of truth for metadata; media
 * files are only ever removed by an explicit `delete` call.
 */
export class ClipStore {
  private index: ClipMeta[]
  private readonly now: () => Date

  constructor(private readonly options: ClipStoreOptions) {
    mkdirSync(options.clipsDir, { recursive: true })
    mkdirSync(options.thumbnailsDir, { recursive: true })
    mkdirSync(dirname(options.indexFile), { recursive: true })
    this.now = options.now ?? (() => new Date())
    this.index = this.loadIndex()
  }

  async add(draft: ClipDraft, data: Uint8Array): Promise<ClipMeta> {
    const createdAt = this.now()
    const game = draft.game?.trim() || undefined
    const trigger: ClipTrigger = draft.trigger ?? 'manual'
    const fileName = this.uniqueFileName(game ?? 'clip', createdAt, trigger, sanitizeExt(draft.ext))
    const filePath = join(this.options.clipsDir, fileName)

    const meta: ClipMeta = {
      id: newId(),
      fileName,
      title: draft.title?.trim() || (game ? `${game} clip` : 'Clip'),
      game,
      trigger,
      eventType: draft.eventType,
      createdAt: createdAt.toISOString(),
      durationSec: draft.durationSec,
      sizeBytes: data.byteLength,
      favorite: false,
      tags: [],
      sourceName: draft.sourceName,
      audioTracks: draft.audioTracks
    }

    const partPath = `${filePath}.part`
    try {
      await writeFile(partPath, data)
      await rename(partPath, filePath)
    } catch (error) {
      await unlink(partPath).catch(() => {})
      throw error
    }

    this.index.push(meta)
    try {
      this.persist()
    } catch (error) {
      this.index.pop()
      await unlink(filePath).catch(() => {})
      throw error
    }
    return meta
  }

  list(filter: Partial<ClipFilter> = {}): ClipListPage {
    const page = Math.max(1, Math.floor(filter.page ?? 1))
    const pageSize = Math.min(MAX_CLIP_PAGE_SIZE, Math.max(1, Math.floor(filter.pageSize ?? DEFAULT_PAGE_SIZE)))

    let items = this.index.slice()

    const search = filter.search?.trim().toLowerCase()
    if (search) {
      items = items.filter((clip) =>
        [clip.title, clip.game, clip.fileName, clip.sourceName, ...clip.tags]
          .filter(Boolean)
          .join(' ')
          .toLowerCase()
          .includes(search)
      )
    }
    if (filter.game) {
      const game = filter.game.toLowerCase()
      items = items.filter((clip) => clip.game?.toLowerCase() === game)
    }
    if (filter.favorite !== undefined) items = items.filter((clip) => clip.favorite === filter.favorite)
    if (filter.trigger) items = items.filter((clip) => clip.trigger === filter.trigger)
    if (filter.tag) items = items.filter((clip) => clip.tags.includes(filter.tag!))

    const sorters: Record<NonNullable<ClipFilter['sort']>, (a: ClipMeta, b: ClipMeta) => number> = {
      newest: (a, b) => b.createdAt.localeCompare(a.createdAt),
      oldest: (a, b) => a.createdAt.localeCompare(b.createdAt),
      largest: (a, b) => b.sizeBytes - a.sizeBytes,
      longest: (a, b) => (b.durationSec ?? 0) - (a.durationSec ?? 0)
    }
    items.sort(sorters[filter.sort ?? 'newest'])

    return {
      items: items.slice((page - 1) * pageSize, page * pageSize),
      total: items.length,
      page,
      pageSize
    }
  }

  get(id: string): ClipMeta | undefined {
    return this.index.find((clip) => clip.id === id)
  }

  /** Absolute path of the clip file, or null when the id is unknown. */
  getFilePath(id: string): string | null {
    const clip = this.get(id)
    return clip ? join(this.options.clipsDir, clip.fileName) : null
  }

  update(id: string, patch: ClipUpdate): ClipMeta {
    const clip = this.get(id)
    if (!clip) throw new Error(`clip not found: ${id}`)
    for (const [key, value] of Object.entries(patch)) {
      if (value !== undefined) (clip as unknown as Record<string, unknown>)[key] = value
    }
    this.persist()
    return clip
  }

  /** Removes the index entry, the clip file and its thumbnail. */
  async delete(id: string): Promise<boolean> {
    const position = this.index.findIndex((clip) => clip.id === id)
    if (position === -1) return false
    const [clip] = this.index.splice(position, 1)
    this.persist()
    await unlink(join(this.options.clipsDir, clip.fileName)).catch(() => {})
    if (clip.thumbnailFile) {
      await unlink(join(this.options.thumbnailsDir, clip.thumbnailFile)).catch(() => {})
    }
    return true
  }

  private uniqueFileName(base: string, date: Date, trigger: ClipTrigger, ext: string): string {
    const stem = `${slugify(base)}_${formatTimestamp(date)}_${trigger}`
    let fileName = `${stem}.${ext}`
    let suffix = 2
    while (
      this.index.some((clip) => clip.fileName === fileName) ||
      existsSync(join(this.options.clipsDir, fileName))
    ) {
      fileName = `${stem}-${suffix++}.${ext}`
    }
    return fileName
  }

  private loadIndex(): ClipMeta[] {
    try {
      if (!existsSync(this.options.indexFile)) return []
      const raw: unknown = JSON.parse(readFileSync(this.options.indexFile, 'utf8'))
      return clipIndexSchema.parse(raw).clips
    } catch {
      // Keep a corrupt index aside instead of silently overwriting the user's history.
      try {
        renameSync(this.options.indexFile, `${this.options.indexFile}.corrupt-${Date.now()}`)
      } catch {
        // ignore: the next persist() will rewrite a fresh index
      }
      return []
    }
  }

  private persist(): void {
    const tmp = `${this.options.indexFile}.tmp`
    writeFileSync(tmp, JSON.stringify({ version: 1, clips: this.index }, null, 2))
    renameSync(tmp, this.options.indexFile)
  }
}
