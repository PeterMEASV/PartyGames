import { useCountUp } from './hooks/useCountUp.ts'

/** A number that climbs to its value instead of snapping there. */
export function Count({ value, prefix = '' }: { value: number; prefix?: string }) {
  const shown = useCountUp(value)
  return (
    <>
      {prefix}
      {shown}
    </>
  )
}
