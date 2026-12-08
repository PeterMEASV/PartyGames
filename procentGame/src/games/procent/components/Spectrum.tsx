import type { CSSProperties } from 'react'
import type { Theme } from '../game/types.ts'

export interface Marker {
  value: number
  label: string
  /** secret = the answer; guess = someone else's; you = the viewer's own guess. */
  kind: 'secret' | 'guess' | 'you'
  side?: 'above' | 'below'
}

interface SpectrumProps {
  theme: Theme
  markers?: Marker[]
  slider?: {
    value: number
    onChange: (value: number) => void
    disabled?: boolean
  }
}

/** Markers closer than this (in % of the bar) would overprint, so they get pushed out a row. */
const MIN_GAP = 9
const MAX_ROWS = 4

/**
 * Packs markers into rows so labels never sit on top of one another. Each marker takes the
 * nearest row to the bar whose last occupant is far enough away.
 */
function assignRows(markers: Marker[]): Map<Marker, number> {
  const rows = new Map<Marker, number>()
  const lastValueInRow: number[] = []

  for (const marker of [...markers].sort((a, b) => a.value - b.value)) {
    let row = lastValueInRow.findIndex((last) => marker.value - last >= MIN_GAP)
    if (row === -1) {
      row = Math.min(lastValueInRow.length, MAX_ROWS - 1)
    }
    lastValueInRow[row] = marker.value
    rows.set(marker, row)
  }

  return rows
}

export function Spectrum({ theme, markers = [], slider }: SpectrumProps) {
  const above = markers.filter((m) => (m.side ?? 'above') === 'above')
  const below = markers.filter((m) => m.side === 'below')
  const rowsAbove = assignRows(above)
  const rowsBelow = assignRows(below)

  const laneRows = (rows: Map<Marker, number>) =>
    rows.size === 0 ? 1 : Math.max(...rows.values()) + 1

  const style = {
    '--rows-above': laneRows(rowsAbove),
    '--rows-below': laneRows(rowsBelow),
  } as CSSProperties

  // --i staggers the entrance so a crowded reveal drops guesses onto the bar one after another.
  const render = (marker: Marker, row: number, side: 'above' | 'below', index: number) => (
    <div
      key={`${side}-${marker.kind}-${marker.label}-${marker.value}`}
      className={`marker marker-${marker.kind} marker-${side}`}
      style={{ left: `${marker.value}%`, '--row': row, '--i': index } as CSSProperties}
    >
      <span className="marker-label">{marker.label}</span>
      <span className="marker-value">{marker.value}</span>
      <span className="marker-stem" />
    </div>
  )

  return (
    <div className="spectrum">
      <p className="spectrum-question">
        {theme.question}
        <span className={`theme-tag ${theme.pack === 'unhinged' ? 'spicy' : ''}`}>{theme.packName}</span>
      </p>

      <div className="spectrum-track-wrap" style={style}>
        <div className="spectrum-track" aria-hidden="true" />

        {above.map((m, i) => render(m, rowsAbove.get(m) ?? 0, 'above', i))}
        {below.map((m, i) => render(m, rowsBelow.get(m) ?? 0, 'below', above.length + i))}

        {slider && (
          <input
            className="spectrum-slider"
            type="range"
            min={0}
            max={100}
            step={1}
            value={slider.value}
            disabled={slider.disabled}
            onChange={(event) => slider.onChange(Number(event.target.value))}
            aria-label={`${theme.question} — 0 is ${theme.lowLabel}, 100 is ${theme.highLabel}`}
          />
        )}
      </div>

      <div className="spectrum-ends">
        <span>
          <strong>0</strong> {theme.lowLabel}
        </span>
        <span>
          {theme.highLabel} <strong>100</strong>
        </span>
      </div>
    </div>
  )
}
