import { Count } from '../../../shared/Count.tsx'
import { Leaderboard } from './Leaderboard.tsx'
import { LobbyPanel } from './LobbyPanel.tsx'
import { RoundPanel } from './RoundPanel.tsx'
import type { RoomState } from '../game/types.ts'
import type { GameActions } from '../game/useGameConnection.ts'

interface RoomScreenProps {
  room: RoomState
  actions: GameActions
}

export function RoomScreen({ room, actions }: RoomScreenProps) {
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
              <span className="label">{room.mode === 'Teams' ? 'Teams' : 'Free-for-all'}</span>
              <span className="code">
                Round {Math.min(room.currentRound, room.totalRounds)} / {room.totalRounds}
              </span>
            </>
          )}
        </div>

        <div className="room-meta score">
          <span className="label">{room.mode === 'Teams' ? 'Your team' : 'Your score'}</span>
          <span className="code">
            <Count value={yourScore(room)} />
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

function yourScore(room: RoomState): number {
  const me = room.players.find((p) => p.isYou)
  if (!me) return 0
  if (room.mode === 'Teams') {
    return room.teams.find((t) => t.id === me.teamId)?.score ?? 0
  }
  return me.score
}

/** A one-line strip of who is doing what this round, with running scores. */
function Standings({ room }: { room: RoomState }) {
  if (room.mode === 'Teams') {
    return (
      <ul className="standings">
        {room.teams.map((team) => {
          const members = team.memberIds
            .map((id) => room.players.find((p) => p.id === id))
            .filter((p) => p !== undefined)
          return (
            <li key={team.id} className={members.some((p) => p.isYou) ? 'you' : ''}>
              <span className="standing-name">{team.name}</span>
              <span className="standing-members">
                {members.map((p) => (
                  <PlayerChip key={p.id} name={p.name} role={p.role} done={p.done} connected={p.isConnected} boosted={p.boosted} />
                ))}
              </span>
              <span className="standing-score">
                <Count value={team.score} />
              </span>
            </li>
          )
        })}
      </ul>
    )
  }

  return (
    <ul className="standings">
      {room.players.map((p) => (
        <li key={p.id} className={p.isYou ? 'you' : ''}>
          <span className="standing-members">
            <PlayerChip name={p.name} role={p.role} done={p.done} connected={p.isConnected} boosted={p.boosted} />
          </span>
          <span className="standing-score">
            <Count value={p.score} />
          </span>
        </li>
      ))}
    </ul>
  )
}

function PlayerChip({
  name,
  role,
  done,
  connected,
  boosted,
}: {
  name: string
  role: string | null
  done: boolean | null
  connected: boolean
  boosted: boolean
}) {
  const classes = ['chip']
  if (role === 'ClueGiver') classes.push('clue-giver')
  if (done === true) classes.push('done')
  if (!connected) classes.push('away')

  return (
    <span className={classes.join(' ')} title={role ?? undefined}>
      {name}
      {role === 'ClueGiver' && <span className="chip-mark" aria-label="clue giver">★</span>}
      {done === true && role !== 'ClueGiver' && <span className="chip-mark" aria-label="done">✓</span>}
      {!connected && <span className="chip-mark" aria-label="away">·</span>}
      {boosted && <span className="boost small" title="Catch-up: behind most of the field, so points are multiplied">×1.5</span>}
    </span>
  )
}
