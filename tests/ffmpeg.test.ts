import { execFileSync } from 'node:child_process'
import { existsSync, mkdirSync, rmSync, statSync } from 'node:fs'
import { join } from 'node:path'
import { afterAll, beforeAll, describe, expect, it } from 'vitest'
import { Ffmpeg, parseMediaInfo, resolveFfmpegPath } from '../src/main/services/ffmpeg'

const root = join(process.cwd(), '.test-tmp', 'ffmpeg')
const input = join(root, 'fixture.mp4')
let ffmpeg: Ffmpeg

beforeAll(() => {
  rmSync(root, { recursive: true, force: true })
  mkdirSync(root, { recursive: true })
  execFileSync(
    resolveFfmpegPath(),
    [
      '-y',
      '-hide_banner',
      '-f',
      'lavfi',
      '-i',
      'testsrc=size=320x240:rate=30:duration=2',
      '-f',
      'lavfi',
      '-i',
      'sine=frequency=440:duration=2',
      '-c:v',
      'libx264',
      '-pix_fmt',
      'yuv420p',
      '-c:a',
      'aac',
      '-shortest',
      input
    ],
    { stdio: 'ignore', timeout: 60_000 }
  )
  ffmpeg = new Ffmpeg()
})

afterAll(() => {
  ffmpeg.dispose()
  rmSync(root, { recursive: true, force: true })
})

describe('parseMediaInfo', () => {
  it('parses wrapped stream lines', () => {
    const info = parseMediaInfo(
      [
        '  Duration: 00:01:30.50, start: 0.000000, bitrate: 5000 kb/s',
        '  Stream #0:0: Video: h264, yuv420p, 1920x1080 [SAR 1:1 DAR 16:9], 5000',
        '    kb/s, 59.94 fps, 59.94 tbr, 90k tbn',
        '  Stream #0:1: Audio: aac, 48000 Hz, stereo, fltp'
      ].join('\n')
    )

    expect(info.durationSec).toBeCloseTo(90.5)
    expect(info.width).toBe(1920)
    expect(info.height).toBe(1080)
    expect(info.fps).toBeCloseTo(59.94)
    expect(info.videoCodec).toBe('h264')
    expect(info.audioTracks).toBe(1)
  })
})

describe('Ffmpeg', () => {
  it('probes duration, dimensions, fps and audio tracks', async () => {
    const info = await ffmpeg.probe(input)

    expect(info.durationSec).toBeCloseTo(2, 0)
    expect(info.width).toBe(320)
    expect(info.height).toBe(240)
    expect(info.fps).toBeCloseTo(30, 0)
    expect(info.videoCodec).toBe('h264')
    expect(info.audioTracks).toBe(1)
  }, 60_000)

  it('writes a non-empty thumbnail', async () => {
    const out = join(root, 'thumb.png')
    await ffmpeg.thumbnail(input, out, 1)

    expect(existsSync(out)).toBe(true)
    expect(statSync(out).size).toBeGreaterThan(0)
  }, 60_000)

  it('trims to roughly one second', async () => {
    const out = join(root, 'trimmed.mp4')
    const result = await ffmpeg.trim(input, 0.5, 1.5, { output: out })

    expect(result).toBe(out)
    const info = await ffmpeg.probe(out)
    expect(info.durationSec).toBeGreaterThan(0.4)
    expect(info.durationSec).toBeLessThan(1.8)
  }, 60_000)
})
