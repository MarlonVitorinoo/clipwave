import { globalShortcut } from 'electron'
import type { HotkeyAction, HotkeyConflict, HotkeySettings } from '@shared/types'

const ACTIONS: HotkeyAction[] = ['saveClip', 'toggleBuffer', 'toggleAutoClip']

/**
 * (Re)registers the global hotkeys from settings. Returns the shortcuts that could
 * not be registered (usually because another app already owns the accelerator).
 */
export function registerShortcuts(
  hotkeys: HotkeySettings,
  handlers: Record<HotkeyAction, () => void>
): HotkeyConflict[] {
  globalShortcut.unregisterAll()
  const conflicts: HotkeyConflict[] = []

  for (const action of ACTIONS) {
    const accelerator = hotkeys[action].trim()
    if (!accelerator) continue
    let registered = false
    try {
      registered = globalShortcut.register(accelerator, handlers[action])
    } catch {
      registered = false // invalid accelerator syntax
    }
    if (!registered) conflicts.push({ action, accelerator })
  }

  return conflicts
}

export function unregisterShortcuts(): void {
  globalShortcut.unregisterAll()
}
