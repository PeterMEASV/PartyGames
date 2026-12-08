import type { CSSProperties } from 'react'
import { Count } from '../../../shared/Count.tsx'
import type { RoomState } from '../game/types.ts'
import type { GameActions } from '../game/useGameConnection.ts'

interface LeaderboardProps {
  room: RoomState
  actions: GameActions
}

export function Leaderboard({ room, actions }: LeaderboardProps) {
  const entries = room.leaderboard ?? []
  const winner = entries[0]
  const tied = entries.filter((e) => e.rank === 1).length > 1

  return (
    <div className="round-body">
      <div className="final-head">
        <p className="role-tag">Final results</p>
        <h2 className="final-title">
          {winner ? (tied ? 'A tie at the top' : `${winner.name} takes it`) : 'Nobody scored'}
        </h2>
        <p className="muted">
          {room.totalRounds} {room.totalRounds === 1 ? 'round' : 'rounds'} · {room.mode === 'Teams' ? 'Teams' : 'Free-for-all'}
        </p>
      </div>

      <ol className="leaderboard">
        {entries.map((entry, i) => (
          <li
            key={entry.name}
            className={[entry.isYou ? 'you' : '', entry.rank === 1 ? 'top' : ''].filter(Boolean).join(' ')}
            style={{ '--i': i } as CSSProperties}
          >
            <span className="lb-rank">{entry.rank}</span>
            <span className="lb-who">
              <strong>{entry.name}</strong>
              {entry.members && <span className="muted"> {entry.members.join(' & ')}</span>}
              {entry.bestGuess ? (
                <span className="lb-best">
                  Best: “{entry.bestGuess.clue}” → {entry.bestGuess.guess}
                  <span className="muted">
                    {' '}
                    (it was {entry.bestGuess.actual}, +{entry.bestGuess.points}, round {entry.bestGuess.roundNumber})
                  </span>
                </span>
              ) : (
                <span className="lb-best muted">No guesses landed.</span>
              )}
            </span>
            <span className="lb-score">
              <Count value={entry.score} />
            </span>
          </li>
        ))}
      </ol>

      {room.youAreHost ? (
        <button type="button" className="primary" onClick={actions.playAgain}>
          Back to the lobby
        </button>
      ) : (
        <p className="waiting muted">The host can take everyone back to the lobby.</p>
      )}
    </div>
  )
}
