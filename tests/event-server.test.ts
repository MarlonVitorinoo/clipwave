import { afterEach, describe, expect, it } from 'vitest'
import { EventServer } from '../src/main/services/event-server'
import type { GameEvent } from '../src/shared/types'

const servers: EventServer[] = []

async function start(options: { token?: string } = {}): Promise<{ server: EventServer; port: number; events: GameEvent[] }> {
  const events: GameEvent[] = []
  const server = new EventServer({ port: 0, token: options.token, onEvent: (event) => events.push(event) })
  const port = await server.start()
  servers.push(server)
  return { server, port, events }
}

function post(port: number, body: unknown, headers: Record<string, string> = {}): Promise<Response> {
  return fetch(`http://127.0.0.1:${port}/event`, {
    method: 'POST',
    headers: { 'content-type': 'application/json', ...headers },
    body: typeof body === 'string' ? body : JSON.stringify(body)
  })
}

afterEach(async () => {
  while (servers.length > 0) await servers.pop()!.stop()
})

describe('EventServer', () => {
  it('answers health checks and binds loopback only', async () => {
    const { server, port } = await start()

    expect(server.address).toBe('127.0.0.1')
    const response = await fetch(`http://127.0.0.1:${port}/health`)
    expect(response.status).toBe(200)
    expect(await response.json()).toEqual({ ok: true, app: 'Clipwave' })
  })

  it('emits a validated game event', async () => {
    const { port, events } = await start()

    const response = await post(port, { game: 'Valorant', type: 'ace', detail: '1v5' })

    expect(response.status).toBe(204)
    expect(events).toHaveLength(1)
    expect(events[0]).toMatchObject({ game: 'Valorant', type: 'ace', detail: '1v5' })
    expect(new Date(events[0].ts).toISOString()).toBe(events[0].ts)
  })

  it('rejects invalid payloads', async () => {
    const { port, events } = await start()

    expect((await post(port, { game: 'Valorant' })).status).toBe(400)
    expect((await post(port, { type: '' })).status).toBe(400)
    expect((await post(port, 'not-json')).status).toBe(400)
    expect(events).toHaveLength(0)
  })

  it('requires the bearer token when one is configured', async () => {
    const { port, events } = await start({ token: 's3cret' })

    expect((await post(port, { type: 'kill' })).status).toBe(401)
    expect((await post(port, { type: 'kill' }, { authorization: 'Bearer nope' })).status).toBe(401)
    expect((await post(port, { type: 'kill' }, { authorization: 'Bearer s3cret' })).status).toBe(204)
    expect(events).toHaveLength(1)
  })

  it('returns 404 for unknown routes', async () => {
    const { port } = await start()
    expect((await fetch(`http://127.0.0.1:${port}/nope`)).status).toBe(404)
  })
})
