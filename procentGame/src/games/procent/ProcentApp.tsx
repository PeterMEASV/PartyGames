import { Link } from 'react-router'
import { RoomScreen } from './components/RoomScreen.tsx'
import { JoinScreen } from '../../shared/JoinScreen.tsx'
import { useRoomUrl } from '../../shared/useRoomUrl.ts'
import { useGameConnection } from './game/useGameConnection.ts'

/**
 * Quick Procent, mounted by the shell at /procent. Owns its own hub connection; the shell only
 * hands over a room code from the URL, if there was one.
 */
export function ProcentApp({ initialCode }: { initialCode?: string }) {
  const { status, room, error, resuming, dismissError, actions } = useGameConnection()
  useRoomUrl('/procent', room?.code ?? null)

  return (
    <main className="app">
      <nav className="shell-nav">
        <Link to="/" className="shell-back">
          ← All games
        </Link>
        <span className="shell-game">Quick Procent</span>
      </nav>

      {status !== 'connected' && (
        <div className={`banner status-${status}`}>
          {status === 'connecting' && 'Connecting to the server…'}
          {status === 'reconnecting' && 'Lost the connection. Reconnecting…'}
          {status === 'disconnected' && 'Not connected. Start the API and reload.'}
        </div>
      )}

      {error && (
        <div className="banner error" role="alert">
          {error}
          <button type="button" className="banner-dismiss" onClick={dismissError} aria-label="Dismiss">
            ×
          </button>
        </div>
      )}

      {room !== null ? (
        <RoomScreen room={room} actions={actions} />
      ) : resuming ? (
        // We still hold a token, so do not flash the home screen at someone who has a seat.
        <div className="panel home centered">
          <h2>Getting you back into your room…</h2>
        </div>
      ) : (
        <JoinScreen
          key={initialCode ?? ''}
          title="Quick Procent"
          tagline="One of you sees a secret number. Say one word. The others guess how high it was."
          busy={status !== 'connected'}
          initialCode={initialCode}
          onCreate={actions.createRoom}
          onJoin={actions.joinRoom}
        />
      )}
    </main>
  )
}
