import type { CSSProperties } from 'react'

const PIECES = 16

/** A one-shot shower of confetti from the middle of its container, for a guess that lands. */
export function Burst() {
  return (
    <span className="burst" aria-hidden="true">
      {Array.from({ length: PIECES }, (_, i) => (
        <i key={i} style={{ '--i': i, '--n': PIECES } as CSSProperties} />
      ))}
    </span>
  )
}
