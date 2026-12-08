import { useState } from 'react'

interface JoinScreenProps {
  title: string
  tagline: string
  busy: boolean
  /** A room code that arrived in the URL (/impostor/AB12). Puts the screen in join-this-room mode. */
  initialCode?: string
  onCreate: (playerName: string) => void
  onJoin: (code: string, playerName: string) => void
}

/**
 * Name, then create a room or join one.
 *
 * Arriving with a code in the URL means somebody was invited, so the screen commits to that:
 * one field, one button, and creating a room demoted to a link. Otherwise the highlighted
 * button would be "Create a room" and the natural reflex is to press it — which is exactly how
 * an invited player ends up alone in a brand new room.
 */
export function JoinScreen({ title, tagline, busy, initialCode, onCreate, onJoin }: JoinScreenProps) {
  const [name, setName] = useState('')
  const [code, setCode] = useState(initialCode ?? '')
  // They can still opt out of the invite and start their own room.
  const [invited, setInvited] = useState(initialCode !== undefined && initialCode.length > 0)

  const named = name.trim().length > 0 && !busy

  if (invited) {
    return (
      <div className="panel home">
        <header className="home-header">
          <p className="invited-label">You have been invited to</p>
          <h1 className="invited-code">{code}</h1>
          <p className="tagline">{title}</p>
        </header>

        <form
          className="invited-form"
          onSubmit={(event) => {
            event.preventDefault()
            if (named) onJoin(code, name)
          }}
        >
          <label className="field">
            <span>Your name</span>
            <input
              value={name}
              maxLength={20}
              placeholder="e.g. Sam"
              autoFocus
              onChange={(event) => setName(event.target.value)}
            />
          </label>

          <button type="submit" className="primary" disabled={!named}>
            Join room {code}
          </button>
        </form>

        <button type="button" className="ghost" onClick={() => setInvited(false)}>
          or start a new room instead
        </button>
      </div>
    )
  }

  const canPlay = named

  return (
    <div className="panel home">
      <header className="home-header">
        <h1>{title}</h1>
        <p className="tagline">{tagline}</p>
      </header>

      <label className="field">
        <span>Your name</span>
        <input
          value={name}
          maxLength={20}
          placeholder="e.g. Sam"
          onChange={(event) => setName(event.target.value)}
        />
      </label>

      <button type="button" className="primary" disabled={!canPlay} onClick={() => onCreate(name)}>
        Create a room
      </button>

      <div className="divider">
        <span>or join one</span>
      </div>

      <form
        className="join-row"
        onSubmit={(event) => {
          event.preventDefault()
          if (canPlay && code.trim().length > 0) {
            onJoin(code, name)
          }
        }}
      >
        <input
          className="code-input"
          value={code}
          maxLength={4}
          placeholder="CODE"
          autoCapitalize="characters"
          aria-label="Room code"
          onChange={(event) => setCode(event.target.value.toUpperCase())}
        />
        <button type="submit" disabled={!canPlay || code.trim().length === 0}>
          Join
        </button>
      </form>
    </div>
  )
}
