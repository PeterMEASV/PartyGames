import { graphemes } from './graphemes.ts'

/**
 * Emoji are easy to reach on a phone and miserable on a desktop keyboard, so offer a grid.
 * Curated rather than exhaustive: a few dozen that actually get used to react to something.
 */
const GROUPS: { label: string; emoji: string[] }[] = [
  {
    label: 'Faces',
    emoji: [
      '😀', '😂', '🥲', '😍', '🤩', '😎', '🥳', '😏', '🙃', '😐',
      '😬', '😴', '🤔', '🫠', '😳', '🥺', '😭', '😱', '😡', '🤯',
      '🥴', '🤢', '🤡', '😈', '💀',
    ],
  },
  {
    label: 'People',
    emoji: ['👍', '👎', '👏', '🙌', '🤝', '💪', '🙏', '🫶', '👀', '🧠', '🫡', '🤷', '🤦', '💃', '🕺'],
  },
  {
    label: 'Feelings',
    emoji: ['❤️', '🧡', '💛', '💚', '💙', '💜', '🖤', '💔', '✨', '⭐', '🔥', '💯', '⚡', '🎉', '🚩'],
  },
  {
    label: 'Things',
    emoji: [
      '🍕', '🍺', '🍷', '☕', '🍰', '🌮', '🍟', '🧊', '🛌', '🚗',
      '✈️', '🏠', '💰', '📱', '💻', '🎮', '🎵', '📚', '⏰', '🗑️',
    ],
  },
  {
    label: 'World',
    emoji: ['🐶', '🐱', '🦊', '🐻', '🐸', '🦄', '🐙', '🦋', '🌈', '☀️', '🌧️', '❄️', '🌊', '🌸', '🍀'],
  },
]

interface EmojiPickerProps {
  value: string
  onChange: (value: string) => void
  /** How many the prompt asked for. The picker stops accepting more. */
  max: number
}

export function EmojiPicker({ value, onChange, max }: EmojiPickerProps) {
  const chosen = graphemes(value)
  const full = chosen.length >= max

  return (
    <div className="emoji-picker">
      <div className="emoji-chosen" aria-live="polite">
        {chosen.length === 0 ? (
          <span className="muted">Pick {max}…</span>
        ) : (
          chosen.map((e, i) => (
            <button
              key={`${e}-${i}`}
              type="button"
              className="emoji-chip"
              title="Remove"
              aria-label={`Remove ${e}`}
              onClick={() => onChange(chosen.filter((_, j) => j !== i).join(''))}
            >
              {e}
            </button>
          ))
        )}
        {chosen.length > 0 && (
          <button type="button" className="ghost emoji-clear" onClick={() => onChange('')}>
            Clear
          </button>
        )}
      </div>

      <div className="emoji-grid-wrap">
        {GROUPS.map((group) => (
          <div key={group.label} className="emoji-group">
            <span className="emoji-group-label">{group.label}</span>
            <div className="emoji-grid">
              {group.emoji.map((e) => (
                <button
                  key={e}
                  type="button"
                  className="emoji-option"
                  disabled={full}
                  aria-label={e}
                  onClick={() => onChange(value + e)}
                >
                  {e}
                </button>
              ))}
            </div>
          </div>
        ))}
      </div>
    </div>
  )
}
