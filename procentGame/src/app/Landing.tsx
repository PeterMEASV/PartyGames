import { useEffect, useState, type CSSProperties } from 'react'
import { useNavigate } from 'react-router'
import { fetchGames, lookupRoom, type GameInfo } from './api.ts'
import { findGame, games, type GameEntry } from '../games/registry.ts'

/**
 * The front door: pick a game, or type a code and be taken to whichever game it belongs to.
 * The server's catalogue decides what is available; the client registry decides how to render it.
 */
export function Landing() {
  const navigate = useNavigate()
  const [catalogue, setCatalogue] = useState<GameInfo[] | null>(null)
  const [offline, setOffline] = useState(false)

  useEffect(() => {
    let cancelled = false
    fetchGames()
      .then((list) => {
        if (!cancelled) setCatalogue(list)
      })
      .catch(() => {
        // The registry still knows the games; we just cannot confirm availability.
        if (!cancelled) setOffline(true)
      })
    return () => {
      cancelled = true
    }
  }, [])

  // Registry order, enriched with whatever the server said about each id.
  const cards = games.map((entry) => ({
    entry,
    info: catalogue?.find((g) => g.id === entry.id) ?? null,
  }))

  const held = games
    .map((entry) => ({ entry, seat: entry.getSession() }))
    .filter((x): x is { entry: GameEntry; seat: { roomCode: string } } => x.seat !== null)

  return (
    <main className="app landing">
      <header className="landing-header">
        <h1>Friendship Games</h1>
        <p className="tagline">Pick a game. Everyone joins with a four-letter code.</p>
      </header>

      {held.length > 0 && (
        <section className="rejoin">
          {held.map(({ entry, seat }) => (
            <button
              key={entry.id}
              type="button"
              className="rejoin-card"
              aria-label={`Go back into ${entry.name}, room ${seat.roomCode}`}
              onClick={() => navigate(`${entry.path}/${seat.roomCode}`)}
            >
              <span className="rejoin-label">You still have a seat</span>
              <span className="rejoin-detail">
                {entry.name} · room <strong>{seat.roomCode}</strong>
              </span>
              <span className="rejoin-cta">Go back in</span>
            </button>
          ))}
        </section>
      )}

      <section className="catalogue" aria-label="Games">
        {cards.map(({ entry, info }, i) => {
          const available = info ? info.available : !offline
          return (
            <button
              key={entry.id}
              type="button"
              className={`game-card ${available ? '' : 'unavailable'}`}
              style={{ '--i': i } as CSSProperties}
              disabled={!available}
              // The card is a pile of spans, so name the control for screen readers.
              aria-label={`Play ${info?.name ?? entry.name}`}
              onClick={() => navigate(entry.path)}
            >
              <span className="game-name">{info?.name ?? entry.name}</span>
              <span className="game-tagline">{info?.tagline ?? entry.tagline}</span>
              {info && <span className="game-description">{info.description}</span>}
              <span className="game-meta">
                {info ? `${info.minPlayers}–${info.maxPlayers} players` : offline ? 'Server unreachable' : 'Loading…'}
              </span>
            </button>
          )
        })}
        <div className="game-card coming" aria-hidden="true">
          <span className="game-name">More games</span>
          <span className="game-tagline">This shelf has room. Adding one is a documented recipe.</span>
        </div>
      </section>

      <JoinByCode offline={offline} />

      {offline && (
        <p className="muted landing-note">The server is not answering right now — codes cannot be looked up until it is.</p>
      )}
    </main>
  )
}

/** Type a code; the server says which game it belongs to and the router takes you there. */
function JoinByCode({ offline }: { offline: boolean }) {
  const navigate = useNavigate()
  const [code, setCode] = useState('')
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)

  const submit = async () => {
    setError(null)
    setBusy(true)
    try {
      const room = await lookupRoom(code)
      if (!room) {
        setError('No room with that code.')
        return
      }

      const entry = findGame(room.game)
      if (!entry) {
        setError('That code is for a game this client does not know.')
        return
      }

      navigate(`${entry.path}/${room.code}`)
    } catch {
      setError('Could not reach the server.')
    } finally {
      setBusy(false)
    }
  }

  return (
    <section className="join-by-code">
      <div className="divider">
        <span>Have a code?</span>
      </div>
      <form
        className="join-row"
        onSubmit={(event) => {
          event.preventDefault()
          if (code.trim().length > 0 && !busy) void submit()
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
        <button type="submit" disabled={code.trim().length === 0 || busy || offline}>
          {busy ? 'Looking…' : 'Join'}
        </button>
      </form>
      {error && (
        <p className="muted join-error" role="alert">
          {error}
        </p>
      )}
    </section>
  )
}
