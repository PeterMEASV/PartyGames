import { EmojiPicker } from '../../../shared/EmojiPicker.tsx'
import type { AnswerFormat, PlayerView } from '../game/types.ts'

interface AnswerInputProps {
  format: AnswerFormat
  emojiCount: number
  placeholder: string
  players: PlayerView[]
  value: string
  onChange: (value: string) => void
}

/**
 * The right input for the shape the prompt asked for. The impostor gets exactly the same control
 * as everyone else — it is driven by the format, which they are told, not by the question.
 */
export function AnswerInput({ format, emojiCount, placeholder, players, value, onChange }: AnswerInputProps) {
  if (format === 'Number') {
    return (
      <input
        className="answer-input number"
        value={value}
        // A soft numeric keypad on phones, and digits only everywhere.
        inputMode="numeric"
        pattern="[0-9]*"
        maxLength={6}
        placeholder={placeholder}
        autoFocus
        onChange={(event) => onChange(event.target.value.replace(/\D/g, ''))}
      />
    )
  }

  if (format === 'Emoji') {
    return <EmojiPicker value={value} onChange={onChange} max={emojiCount} />
  }

  if (format === 'Name') {
    return (
      <div className="name-grid" role="group" aria-label="Pick a name">
        {players.map((p) => (
          <button
            key={p.id}
            type="button"
            className={`name-option ${value === p.name ? 'on' : ''}`}
            aria-pressed={value === p.name}
            onClick={() => onChange(p.name)}
          >
            {p.name}
            {p.isYou && <span className="tag">you</span>}
          </button>
        ))}
      </div>
    )
  }

  return (
    <input
      className="answer-input"
      value={value}
      maxLength={80}
      placeholder={placeholder}
      autoFocus
      onChange={(event) => onChange(event.target.value)}
    />
  )
}
