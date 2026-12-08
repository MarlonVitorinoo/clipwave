import { describe, expect, it } from 'vitest'
import { APP_NAME, APP_VERSION, EVENT_API_PORT, VIDEO_FORMATS } from '../src/shared/constants'

describe('shared constants', () => {
  it('identifies the app', () => {
    expect(APP_NAME).toBe('Clipwave')
    expect(APP_VERSION).toMatch(/^\d+\.\d+\.\d+$/)
  })

  it('keeps the event API on a fixed local port', () => {
    expect(EVENT_API_PORT).toBe(47100)
  })

  it('lists the supported video containers', () => {
    expect(VIDEO_FORMATS).toContain('mp4')
  })
})
