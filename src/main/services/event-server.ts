import { createHash, timingSafeEqual } from 'node:crypto'
import { createServer } from 'node:http'
import type { IncomingMessage, Server, ServerResponse } from 'node:http'
import { z } from 'zod'
import { APP_NAME, EVENT_API_PORT, MAX_EVENT_BODY_BYTES } from '@shared/constants'
import type { GameEvent } from '@shared/types'

const eventPayloadSchema = z.object({
  game: z.string().trim().min(1).max(100).optional(),
  type: z.string().trim().min(1).max(50),
  detail: z.string().trim().max(500).optional()
})

export interface EventServerOptions {
  /** 0 picks an ephemeral port (used by tests). */
  port?: number
  /** When set, requests must send `Authorization: Bearer <token>`. */
  token?: string
  onEvent: (event: GameEvent) => void
}

class HttpError extends Error {
  constructor(
    readonly status: number,
    message: string
  ) {
    super(message)
  }
}

function readBody(req: IncomingMessage): Promise<string> {
  return new Promise((resolve, reject) => {
    const chunks: Buffer[] = []
    let size = 0
    let tooLarge = false

    req.on('data', (chunk: Buffer) => {
      size += chunk.length
      if (size > MAX_EVENT_BODY_BYTES) {
        tooLarge = true
        return
      }
      chunks.push(chunk)
    })
    req.on('end', () => {
      if (tooLarge) reject(new HttpError(413, 'payload too large'))
      else resolve(Buffer.concat(chunks).toString('utf8'))
    })
    req.on('error', reject)
  })
}

/**
 * Local HTTP API for game integrations, bound to 127.0.0.1 only.
 * POST /event feeds auto-clip; GET /health is a liveness check.
 */
export class EventServer {
  private server: Server | null = null
  private boundPort: number | null = null
  private boundAddress: string | null = null

  constructor(private readonly options: EventServerOptions) {}

  get port(): number | null {
    return this.boundPort
  }

  /** Address actually bound (always loopback); null while stopped. */
  get address(): string | null {
    return this.boundAddress
  }

  get token(): string | undefined {
    return this.options.token
  }

  start(): Promise<number> {
    const current = this.boundPort
    if (this.server && current !== null) return Promise.resolve(current)

    const server = createServer((req, res) => {
      void this.handle(req, res)
    })

    return new Promise<number>((resolve, reject) => {
      const onError = (error: NodeJS.ErrnoException): void => {
        server.removeListener('listening', onListening)
        const port = this.options.port ?? EVENT_API_PORT
        reject(
          new Error(
            error.code === 'EADDRINUSE'
              ? `Event API port ${port} is already in use`
              : `Event API failed to start: ${error.message}`
          )
        )
      }
      const onListening = (): void => {
        server.removeListener('error', onError)
        this.server = server
        const address = server.address()
        this.boundPort = typeof address === 'object' && address ? address.port : null
        this.boundAddress = typeof address === 'object' && address ? address.address : null
        resolve(this.boundPort ?? 0)
      }
      server.once('error', onError)
      server.once('listening', onListening)
      // Loopback only: the event API must never be reachable from the network.
      server.listen(this.options.port ?? EVENT_API_PORT, '127.0.0.1')
    })
  }

  async stop(): Promise<void> {
    const server = this.server
    if (!server) return
    this.server = null
    this.boundPort = null
    this.boundAddress = null
    await new Promise<void>((resolve) => {
      server.close(() => resolve())
      // Don't let keep-alive clients hold the app open on quit.
      server.closeAllConnections()
    })
  }

  private async handle(req: IncomingMessage, res: ServerResponse): Promise<void> {
    try {
      const path = new URL(req.url ?? '/', 'http://127.0.0.1').pathname

      if (path === '/health') {
        if (req.method !== 'GET') return this.json(res, 405, { ok: false, error: 'method not allowed' })
        return this.json(res, 200, { ok: true, app: APP_NAME })
      }

      if (path === '/event') {
        if (req.method !== 'POST') return this.json(res, 405, { ok: false, error: 'method not allowed' })
        if (!this.authorized(req)) return this.json(res, 401, { ok: false, error: 'unauthorized' })

        let body: string
        try {
          body = await readBody(req)
        } catch (error) {
          const status = error instanceof HttpError ? error.status : 400
          return this.json(res, status, { ok: false, error: (error as Error).message })
        }

        let payload: unknown
        try {
          payload = JSON.parse(body)
        } catch {
          return this.json(res, 400, { ok: false, error: 'invalid JSON body' })
        }

        const parsed = eventPayloadSchema.safeParse(payload)
        if (!parsed.success) {
          const error = parsed.error.issues.map((issue) => `${issue.path.join('.') || 'body'}: ${issue.message}`).join('; ')
          return this.json(res, 400, { ok: false, error })
        }

        this.options.onEvent({ ...parsed.data, ts: new Date().toISOString() })
        res.writeHead(204).end()
        return
      }

      this.json(res, 404, { ok: false, error: 'not found' })
    } catch {
      if (!res.headersSent) this.json(res, 500, { ok: false, error: 'internal error' })
    }
  }

  private authorized(req: IncomingMessage): boolean {
    const token = this.options.token
    if (!token) return true
    const header = req.headers.authorization
    if (!header?.startsWith('Bearer ')) return false
    // Hash both sides so timingSafeEqual always gets equal-length buffers.
    const expected = createHash('sha256').update(token).digest()
    const provided = createHash('sha256').update(header.slice('Bearer '.length)).digest()
    return timingSafeEqual(expected, provided)
  }

  private json(res: ServerResponse, status: number, body: unknown): void {
    const payload = JSON.stringify(body)
    res.writeHead(status, { 'content-type': 'application/json; charset=utf-8', 'content-length': Buffer.byteLength(payload) })
    res.end(payload)
  }
}
