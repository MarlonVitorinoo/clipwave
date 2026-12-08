import { copyFile } from 'node:fs/promises'
import { extname, join } from 'node:path'
import { app, desktopCapturer, dialog, ipcMain, shell } from 'electron'
import type { IpcMainInvokeEvent, SaveDialogOptions } from 'electron'
import { z } from 'zod'
import { APP_NAME, CODEC_EXTENSIONS, MAX_CLIP_BYTES } from '@shared/constants'
import { IPC_CHANNELS } from '@shared/ipc-channels'
import type { CaptureSource, ClipMeta, Resultado, SystemInfo } from '@shared/types'
import { MAX_CLIP_PAGE_SIZE } from './services/clip-store'
import type { ClipStore } from './services/clip-store'
import type { Ffmpeg } from './services/ffmpeg'
import { settingsPatchSchema } from './services/settings-store'
import type { SettingsStore } from './services/settings-store'
import type { AppPaths } from './services/paths'
import type { Logger } from './services/logger'
import { getMainWindow } from './services/window'

export interface IpcDependencies {
  settings: SettingsStore
  clips: ClipStore
  ffmpeg: Ffmpeg
  paths: AppPaths
  logger: Logger
}

const triggerSchema = z.enum(['manual', 'auto-audio', 'auto-scene', 'auto-event'])

const idSchema = z
  .string()
  .min(1)
  .max(64)
  .regex(/^[A-Za-z0-9_-]+$/, 'invalid clip id')

const clipFilterSchema = z
  .object({
    search: z.string().max(200).optional(),
    game: z.string().max(200).optional(),
    favorite: z.boolean().optional(),
    trigger: triggerSchema.optional(),
    tag: z.string().max(100).optional(),
    sort: z.enum(['newest', 'oldest', 'largest', 'longest']).optional(),
    page: z.number().int().min(1).optional(),
    pageSize: z.number().int().min(1).max(MAX_CLIP_PAGE_SIZE).optional()
  })
  .default({})

const clipUpdateSchema = z.object({
  title: z.string().min(1).max(200).optional(),
  game: z.string().max(100).optional(),
  favorite: z.boolean().optional(),
  tags: z.array(z.string().min(1).max(50)).max(20).optional(),
  trigger: triggerSchema.optional(),
  eventType: z.string().max(50).optional(),
  durationSec: z.number().nonnegative().max(24 * 3600).optional()
})

const binarySchema = z.custom<ArrayBuffer | ArrayBufferView>(
  (value) => value instanceof ArrayBuffer || ArrayBuffer.isView(value),
  'expected binary data'
)

const saveClipSchema = z.object({
  meta: z
    .object({
      title: z.string().max(200).optional(),
      game: z.string().max(100).optional(),
      trigger: triggerSchema.optional(),
      eventType: z.string().max(50).optional(),
      durationSec: z.number().nonnegative().max(24 * 3600).optional(),
      sourceName: z.string().max(200).optional(),
      audioTracks: z.number().int().min(0).max(16).optional()
    })
    .default({}),
  data: binarySchema
    .refine((value) => value.byteLength > 0, 'empty clip data')
    .refine((value) => value.byteLength <= MAX_CLIP_BYTES, `clip exceeds ${MAX_CLIP_BYTES} bytes`)
})

function toBytes(data: ArrayBuffer | ArrayBufferView): Uint8Array {
  if (data instanceof ArrayBuffer) return new Uint8Array(data)
  return new Uint8Array(data.buffer, data.byteOffset, data.byteLength)
}

/** Only the main window's renderer may call privileged handlers. */
function isAuthorized(event: IpcMainInvokeEvent): boolean {
  const window = getMainWindow()
  return !!window && event.sender === window.webContents
}

export function registerIpcHandlers(deps: IpcDependencies): void {
  function registerHandler<I, O>(
    channel: string,
    schema: z.ZodType<I, z.ZodTypeDef, unknown>,
    handler: (input: I) => O | Promise<O>
  ): void {
    ipcMain.handle(channel, async (event, raw: unknown): Promise<Resultado<O>> => {
      if (!isAuthorized(event)) return { ok: false, error: 'unauthorized' }

      const parsed = schema.safeParse(raw)
      if (!parsed.success) {
        const error = parsed.error.issues
          .map((issue) => `${issue.path.join('.') || 'input'}: ${issue.message}`)
          .join('; ')
        return { ok: false, error }
      }

      try {
        return { ok: true, data: await handler(parsed.data) }
      } catch (error) {
        const message = error instanceof Error ? error.message : String(error)
        deps.logger.error(`ipc ${channel}: ${message}`)
        return { ok: false, error: message }
      }
    })
  }

  function requireClipFile(id: string): string {
    const filePath = deps.clips.getFilePath(id)
    if (!filePath) throw new Error(`clip not found: ${id}`)
    return filePath
  }

  async function generateThumbnail(clip: ClipMeta): Promise<void> {
    const source = deps.clips.getFilePath(clip.id)
    if (!source) return
    const thumbnailFile = `${clip.id}.png`
    const atSec = Math.max(0, Math.min(1, (clip.durationSec ?? 2) / 2))
    await deps.ffmpeg.thumbnail(source, join(deps.paths.thumbnails, thumbnailFile), atSec)
    deps.clips.update(clip.id, { thumbnailFile })
  }

  async function exportClip(id: string): Promise<{ path: string | null }> {
    const clip = deps.clips.get(id)
    if (!clip) throw new Error(`clip not found: ${id}`)
    const source = requireClipFile(id)

    const extension = extname(clip.fileName).replace('.', '') || 'mp4'
    const options: SaveDialogOptions = {
      title: 'Exportar clipe',
      defaultPath: join(deps.paths.clips, clip.fileName),
      filters: [{ name: extension.toUpperCase(), extensions: [extension] }]
    }
    const window = getMainWindow()
    const result = window
      ? await dialog.showSaveDialog(window, options)
      : await dialog.showSaveDialog(options)
    if (result.canceled || !result.filePath) return { path: null }

    await copyFile(source, result.filePath)
    return { path: result.filePath }
  }

  registerHandler(IPC_CHANNELS.SETTINGS_GET, z.undefined(), () => deps.settings.get())
  registerHandler(IPC_CHANNELS.SETTINGS_SET, settingsPatchSchema, (patch) => deps.settings.patch(patch))
  registerHandler(IPC_CHANNELS.SETTINGS_RESET, z.undefined(), () => deps.settings.reset())

  registerHandler(IPC_CHANNELS.CLIPS_LIST, clipFilterSchema, (filter) => deps.clips.list(filter))
  registerHandler(IPC_CHANNELS.CLIPS_GET, idSchema, (id) => {
    const clip = deps.clips.get(id)
    if (!clip) throw new Error(`clip not found: ${id}`)
    return clip
  })
  registerHandler(IPC_CHANNELS.CLIPS_SAVE, saveClipSchema, async (request) => {
    const codec = deps.settings.get().capture.codec
    const clip = await deps.clips.add(
      { ...request.meta, trigger: request.meta.trigger ?? 'manual', ext: CODEC_EXTENSIONS[codec] },
      toBytes(request.data)
    )
    void generateThumbnail(clip).catch((error: unknown) => {
      deps.logger.warn(
        `thumbnail generation failed for ${clip.id}: ${error instanceof Error ? error.message : String(error)}`
      )
    })
    return clip
  })
  registerHandler(
    IPC_CHANNELS.CLIPS_UPDATE,
    z.object({ id: idSchema, patch: clipUpdateSchema }),
    ({ id, patch }) => deps.clips.update(id, patch)
  )
  registerHandler(IPC_CHANNELS.CLIPS_DELETE, idSchema, async (id) => {
    if (!(await deps.clips.delete(id))) throw new Error(`clip not found: ${id}`)
    return { id }
  })
  registerHandler(IPC_CHANNELS.CLIPS_REVEAL, idSchema, (id) => {
    shell.showItemInFolder(requireClipFile(id))
    return { id }
  })
  registerHandler(IPC_CHANNELS.CLIPS_OPEN, idSchema, async (id) => {
    const error = await shell.openPath(requireClipFile(id))
    if (error) throw new Error(error)
    return { id }
  })
  registerHandler(IPC_CHANNELS.CLIPS_EXPORT, idSchema, (id) => exportClip(id))

  registerHandler(IPC_CHANNELS.CAPTURE_SOURCES, z.undefined(), async () => {
    const sources = await desktopCapturer.getSources({
      types: ['window', 'screen'],
      thumbnailSize: { width: 320, height: 180 }
    })
    return sources.map(
      (source): CaptureSource => ({
        id: source.id,
        name: source.name,
        thumbnailDataUrl: source.thumbnail.isEmpty() ? undefined : source.thumbnail.toDataURL(),
        kind: source.id.startsWith('screen') ? 'screen' : 'window'
      })
    )
  })

  registerHandler(IPC_CHANNELS.SYSTEM_INFO, z.undefined(), (): SystemInfo => ({
    app: { name: APP_NAME, version: app.getVersion() },
    platform: process.platform,
    arch: process.arch,
    versions: {
      electron: process.versions.electron,
      chrome: process.versions.chrome,
      node: process.versions.node
    },
    paths: {
      data: deps.paths.data,
      clips: deps.paths.clips,
      thumbnails: deps.paths.thumbnails,
      logs: deps.paths.logs,
      settings: deps.paths.settings,
      buffer: deps.paths.buffer
    }
  }))

  registerHandler(IPC_CHANNELS.SYSTEM_OPEN_EXTERNAL, z.string().url().max(2048), async (url) => {
    const parsed = new URL(url)
    if (parsed.protocol !== 'http:' && parsed.protocol !== 'https:') {
      throw new Error('only http(s) links can be opened')
    }
    await shell.openExternal(parsed.toString())
    return { url }
  })
}
