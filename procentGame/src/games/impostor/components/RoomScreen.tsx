import { Leaderboard } from './Leaderboard.tsx'
import { LobbyPanel } from './LobbyPanel.tsx'
import { RoundPanel } from './RoundPanel.tsx'
import { Count } from '../../../shared/Count.tsx'
import type { RoomState } from '../game/types.ts'
import type { ImpostorActions } from '../game/useImpostorConnection.ts'

interface RoomScreenProps {
  room: RoomState
  actions: ImpostorActions
}

export function RoomScreen({ room, actions }: RoomScreenProps) {
  const me = room.players.find((p) => p.isYou)

  return (
    <div className="panel room">
      <header className="room-header">
        <div className="room-meta">
          <span className="label">Room</span>
          <span className="code">{room.code}</span>
        </div>

        <div className="room-meta centre">
          {room.phase === 'Lobby' ? (
            <>
              <span className="label">Lobby</span>
              <span className="code">{room.players.length} here</span>
            </>
          ) : (
            <>
              <span className="label">{stageLabel(room)}</span>
              <span className="code">
                Round {Math.min(room.currentRound, room.totalRounds)} / {room.totalRounds}
              </span>
            </>
          )}
        </div>

        <div className="room-meta score">
          <span className="label">Your score</span>
          <span className="code">
            <Count value={me?.score ?? 0} />
          </span>
        </div>
      </header>

      {room.phase !== 'Lobby' && <Standings room={room} />}

      {room.phase === 'Lobby' && <LobbyPanel room={room} actions={actions} />}
      {(room.phase === 'Playing' || room.phase === 'Reveal') && <RoundPanel room={room} actions={actions} />}
      {room.phase === 'Finished' && <Leaderboard room={room} actions={actions} />}

      <footer className="room-footer">
        <button type="button" className="ghost" onClick={actions.leaveRoom}>
          Leave room
        </button>
      </footer>
    </div>
  )
}

function stageLabel(room: RoomState): string {
  if (room.phase === 'Reveal') return 'Reveal'
  return room.round?.stage === 'Voting' ? 'Voting' : 'Answering'
}

/** Who has done the thing the current stage is waiting on, and everyone's running score. */
function Standings({ room }: { room: RoomState }) {
  return (
    <ul className="standings">
      {room.players.map((p) => {
        const classes = ['chip']
        if (p.done === true) classes.push('done')
        if (!p.isConnected) classes.push('away')

        return (
          <li key={p.id} className={p.isYou ? 'you' : ''}>
            <span className="standing-members">
              <span className={classes.join(' ')}>
                {p.name}
                {p.done === true && <span className="chip-mark" aria-label="done">✓</span>}
                {!p.isConnected && <span className="chip-mark" aria-label="away">·</span>}
              </span>
            </span>
            <span className="standing-score">
              <Count value={p.score} />
            </span>
          </li>
        )
      })}
    </ul>
  )
}
