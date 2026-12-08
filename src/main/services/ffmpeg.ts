import { spawn } from 'node:child_process'
import type { ChildProcess } from 'node:child_process'
import { existsSync, mkdirSync, statSync } from 'node:fs'
import { dirname } from 'node:path'
import ffmpegStatic from 'ffmpeg-static'

export interface MediaInfo {
  durationSec?: number
  width?: number
  height?: number
  fps?: number
  videoCodec?: string
  audioTracks: number
}

export interface FfmpegOptions {
  /** Override the binary path; otherwise ffmpeg-static (or CLIPWAVE_FFMPEG) is used. */
  binary?: string
  timeoutMs?: number
}

export interface TrimOptions {
  /** Force a re-encode instead of trying stream copy first. */
  reencode?: boolean
  /** Output path; defaults to a sibling `*.trim-<timestamp>.mp4`. */
  output?: string
}

const DEFAULT_TIMEOUT_MS = 120_000

/** Resolves the ffmpeg executable for dev and packaged builds. */
export function resolveFfmpegPath(): string {
  let binary = process.env.CLIPWAVE_FFMPEG || ffmpegStatic
  if (!binary) throw new Error('ffmpeg binary not found: install ffmpeg-static or set CLIPWAVE_FFMPEG')
  // electron-builder unpacks native binaries outside the asar archive.
  binary = binary.replace(/app\.asar([\\/])/, 'app.asar.unpacked$1')
  if (!existsSync(binary)) throw new Error(`ffmpeg binary not found at ${binary}`)
  return binary
}

function trimTrailing(text: string, lines = 3): string {
  return text
    .split(/\r?\n/)
    .map((line) => line.trim())
    .filter(Boolean)
    .slice(-lines)
    .join(' | ')
}

/**
 * Parses the metadata ffmpeg prints on stderr for `-i <file>`.
 * Long stream lines are wrapped by ffmpeg, so continuation lines are stitched
 * back onto their stream before fields are matched.
 */
export function parseMediaInfo(log: string): MediaInfo {
  const durationMatch = log.match(/Duration:\s*(\d{2}):(\d{2}):(\d{2}(?:\.\d+)?)/)
  const durationSec = durationMatch
    ? Number(durationMatch[1]) * 3600 + Number(durationMatch[2]) * 60 + Number(durationMatch[3])
    : undefined

  const lines = log.split(/\r?\n/)
  const streams: string[] = []
  for (let i = 0; i < lines.length; i++) {
    if (!lines[i].includes('Stream #')) continue
    let block = lines[i]
    for (let j = i + 1; j < lines.length; j++) {
      const line = lines[j]
      if (line.includes('Stream #') || /^\s*Metadata:/.test(line) || /^\s*(Input|Output) #/.test(line)) break
      block += ` ${line.trim()}`
    }
    streams.push(block)
  }

  const videoLine = streams.find((line) => line.includes('Video:'))
  const info: MediaInfo = { durationSec, audioTracks: streams.filter((line) => line.includes('Audio:')).length }

  if (videoLine) {
    info.videoCodec = videoLine.match(/Video:\s*([a-z0-9_]+)/i)?.[1]
    const size = videoLine.match(/(\d{2,5})x(\d{2,5})(?=[\s,\[])/)
    if (size) {
      info.width = Number(size[1])
      info.height = Number(size[2])
    }
    const fps = videoLine.match(/(\d+(?:\.\d+)?)\s*fps/)
    if (fps) info.fps = Number(fps[1])
  }

  return info
}

/** Runs ffmpeg jobs one at a time so capture/export work never competes for CPU. */
class SerialQueue {
  private tail: Promise<unknown> = Promise.resolve()

  run<T>(task: () => Promise<T>): Promise<T> {
    const result = this.tail.then(task)
    this.tail = result.catch(() => undefined)
    return result
  }
}

interface RunResult {
  code: number | null
  stdout: string
  stderr: string
}

export class Ffmpeg {
  private readonly queue = new SerialQueue()
  private readonly running = new Set<ChildProcess>()
  private readonly binary?: string
  private readonly timeoutMs: number
  private disposed = false

  constructor(options: FfmpegOptions = {}) {
    this.binary = options.binary
    this.timeoutMs = options.timeoutMs ?? DEFAULT_TIMEOUT_MS
  }

  /** Reads duration, dimensions, fps, codec and audio track count. */
  probe(file: string): Promise<MediaInfo> {
    return this.queue.run(async () => {
      if (!existsSync(file)) throw new Error(`media file not found: ${file}`)
      // No output requested: ffmpeg prints metadata then exits non-zero, which is expected.
      const { stderr } = await this.run(['-hide_banner', '-i', file])
      const info = parseMediaInfo(stderr)
      if (info.durationSec === undefined && info.width === undefined) {
        throw new Error(`ffmpeg could not read ${file}: ${trimTrailing(stderr)}`)
      }
      return info
    })
  }

  /** Writes a single-frame PNG at `atSec`. */
  thumbnail(file: string, outPath: string, atSec = 1): Promise<void> {
    return this.queue.run(async () => {
      mkdirSync(dirname(outPath), { recursive: true })
      await this.exec([
        '-y',
        '-hide_banner',
        '-ss',
        String(Math.max(0, atSec)),
        '-i',
        file,
        '-frames:v',
        '1',
        outPath
      ])
      if (!existsSync(outPath) || statSync(outPath).size === 0) {
        throw new Error(`ffmpeg produced no thumbnail at ${outPath}`)
      }
    })
  }

  /**
   * Cuts `[start, end)` out of a file. Tries stream copy first (fast, lossless) and
   * falls back to an h264/aac mp4 re-encode when the container or codec cannot be copied.
   */
  trim(file: string, start: number, end: number, options: TrimOptions = {}): Promise<string> {
    return this.queue.run(async () => {
      const duration = end - start
      if (!(duration > 0)) throw new Error(`invalid trim range: ${start}s..${end}s`)
      const output = options.output ?? `${file.replace(/\.[^.\\/]+$/, '')}.trim-${Date.now()}.mp4`

      if (options.reencode) {
        await this.encode(file, start, duration, output)
        return output
      }

      try {
        await this.exec([
          '-y',
          '-hide_banner',
          '-ss',
          String(start),
          '-i',
          file,
          '-t',
          String(duration),
          '-map',
          '0',
          '-c',
          'copy',
          '-avoid_negative_ts',
          'make_zero',
          output
        ])
        if (existsSync(output) && statSync(output).size > 0) return output
      } catch {
        // Incompatible streams: fall through to the re-encode below.
      }

      await this.encode(file, start, duration, output)
      return output
    })
  }

  /** Remuxes a file into mp4, re-encoding only when the remux fails. */
  toMp4(file: string, output?: string): Promise<string> {
    return this.queue.run(async () => {
      const target = output ?? `${file.replace(/\.[^.\\/]+$/, '')}.mp4`
      if (target === file) return file

      try {
        await this.exec(['-y', '-hide_banner', '-i', file, '-c', 'copy', '-movflags', '+faststart', target])
        if (existsSync(target) && statSync(target).size > 0) return target
      } catch {
        // fall through to re-encode
      }

      await this.exec([
        '-y',
        '-hide_banner',
        '-i',
        file,
        '-c:v',
        'libx264',
        '-preset',
        'veryfast',
        '-pix_fmt',
        'yuv420p',
        '-c:a',
        'aac',
        '-b:a',
        '192k',
        '-movflags',
        '+faststart',
        target
      ])
      if (!existsSync(target) || statSync(target).size === 0) {
        throw new Error(`ffmpeg produced no output at ${target}`)
      }
      return target
    })
  }

  /** Kills running jobs; called on app quit. */
  dispose(): void {
    this.disposed = true
    for (const child of this.running) child.kill()
  }

  private async encode(file: string, start: number, duration: number, output: string): Promise<void> {
    await this.exec([
      '-y',
      '-hide_banner',
      '-ss',
      String(start),
      '-i',
      file,
      '-t',
      String(duration),
      '-c:v',
      'libx264',
      '-preset',
      'veryfast',
      '-pix_fmt',
      'yuv420p',
      '-c:a',
      'aac',
      '-b:a',
      '192k',
      '-movflags',
      '+faststart',
      output
    ])
    if (!existsSync(output) || statSync(output).size === 0) {
      throw new Error(`ffmpeg produced no output at ${output}`)
    }
  }

  private async exec(args: string[]): Promise<RunResult> {
    const result = await this.run(args)
    if (result.code !== 0) {
      throw new Error(`ffmpeg failed (exit ${result.code}): ${trimTrailing(result.stderr)}`)
    }
    return result
  }

  private run(args: string[]): Promise<RunResult> {
    if (this.disposed) return Promise.reject(new Error('ffmpeg is shutting down'))
    const binary = this.binary ?? resolveFfmpegPath()

    return new Promise<RunResult>((resolve, reject) => {
      const child = spawn(binary, args, { windowsHide: true })
      this.running.add(child)
      let stdout = ''
      let stderr = ''
      let timedOut = false

      const timer = setTimeout(() => {
        timedOut = true
        child.kill()
      }, this.timeoutMs)

      child.stdout.on('data', (chunk: Buffer) => {
        stdout += chunk.toString()
      })
      child.stderr.on('data', (chunk: Buffer) => {
        stderr += chunk.toString()
      })
      child.on('error', (error) => {
        clearTimeout(timer)
        this.running.delete(child)
        reject(error)
      })
      child.on('close', (code) => {
        clearTimeout(timer)
        this.running.delete(child)
        if (timedOut) reject(new Error(`ffmpeg timed out after ${this.timeoutMs} ms`))
        else resolve({ code, stdout, stderr })
      })
    })
  }
}
