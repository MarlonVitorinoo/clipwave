import { contextBridge } from 'electron'
import type { WindowApi } from '../shared/types'

const api: WindowApi = {
  platform: process.platform,
  versions: {
    electron: process.versions.electron,
    chrome: process.versions.chrome,
    node: process.versions.node
  }
}

contextBridge.exposeInMainWorld('api', api)
