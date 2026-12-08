import { appendFileSync } from 'node:fs'
import { join } from 'node:path'
import { getPaths } from './paths'

type Level = 'info' | 'warn' | 'error'

function write(level: Level, scope: string, message: string): void {
  const line = `${new Date().toISOString()} [${level.toUpperCase()}] [${scope}] ${message}\n`

  if (level === 'error') console.error(line.trimEnd())
  else console.log(line.trimEnd())

  try {
    appendFileSync(join(getPaths().logs, 'clipwave.log'), line)
  } catch {
    // logging must never crash the app
  }
}

export interface Logger {
  info: (message: string) => void
  warn: (message: string) => void
  error: (message: string) => void
}

export function createLogger(scope: string): Logger {
  return {
    info: (message) => write('info', scope, message),
    warn: (message) => write('warn', scope, message),
    error: (message) => write('error', scope, message)
  }
}
