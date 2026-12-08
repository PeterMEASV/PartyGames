import { useEffect, useRef, useState } from 'react'

const DURATION_MS = 700

/**
 * Eases a number from its previous value to the new one. Scores and points feel earned when
 * they climb rather than snap. Honours prefers-reduced-motion by jumping straight to the end.
 */
export function useCountUp(target: number): number {
  const [shown, setShown] = useState(target)
  const fromRef = useRef(target)

  useEffect(() => {
    const from = fromRef.current
    if (from === target) return

    const reduce = window.matchMedia?.('(prefers-reduced-motion: reduce)').matches ?? false
    const start = performance.now()
    let frame = 0

    const tick = (now: number) => {
      const t = reduce ? 1 : Math.min(1, (now - start) / DURATION_MS)
      const eased = 1 - (1 - t) ** 3
      setShown(Math.round(from + (target - from) * eased))
      if (t < 1) {
        frame = requestAnimationFrame(tick)
      } else {
        fromRef.current = target
      }
    }

    frame = requestAnimationFrame(tick)
    return () => cancelAnimationFrame(frame)
  }, [target])

  return shown
}
