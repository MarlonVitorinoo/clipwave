import { Waves } from 'lucide-react'
import { PRODUCT_TAGLINE } from '@shared/constants'

export default function App() {
  return (
    <main className="splash">
      <h1 className="splash__wordmark">Clipwave</h1>
      <p className="splash__tagline">{PRODUCT_TAGLINE}</p>
      <span className="splash__badge">
        <Waves size={14} aria-hidden="true" />
        early foundation
      </span>
    </main>
  )
}
