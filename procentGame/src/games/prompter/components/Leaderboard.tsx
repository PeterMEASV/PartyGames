import type { CSSProperties } from 'react'
import { Gallery } from './Gallery.tsx'
import { MedalTable } from './TournamentPanel.tsx'
import { Count } from '../../../shared/Count.tsx'
import type { RoomState } from '../game/types.ts'
import type { PrompterActions } from '../game/usePrompterConnection.ts'

interface LeaderboardProps {
  room: RoomState
  actions: PrompterActions
}

export function Leaderboard({ room, actions }: LeaderboardProps) {
  if (room.mode === 'Tournament') return <MedalTable room={room} actions={actions} />

  const entries = room.leaderboard ?? []
  const winner = entries[0]
  const tied = entries.filter((e) => e.rank === 1).length > 1

  return (
    <div className="round-body">
      <div className="final-head">
        <p className="role-tag">Final results</p>
        <h2 className="final-title">
          {winner && winner.score > 0 ? (tied ? 'A tie at the top' : `${winner.name} takes it`) : 'Nobody scored'}
        </h2>
        <p className="muted">
          {room.totalRounds} {room.totalRounds === 1 ? 'round' : 'rounds'} of questionable masterpieces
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
              <span className="lb-best muted">{summarise(entry.votesReceived, entry.roundsWon)}</span>
            </span>
            <span className="lb-score">
              <Count value={entry.score} />
            </span>
          </li>
        ))}
      </ol>

      <Gallery room={room} />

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

function summarise(votes: number, wins: number): string {
  const parts = [`${votes} ${votes === 1 ? 'vote' : 'votes'}`]
  if (wins > 0) parts.push(`won ${wins} ${wins === 1 ? 'round' : 'rounds'}`)
  return parts.join(' · ')
}
