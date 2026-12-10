import { InviteLink } from '../../../shared/InviteLink.tsx'
import { useState, type CSSProperties } from 'react'
import type { RoomState } from '../game/types.ts'
import type { PrompterActions } from '../game/usePrompterConnection.ts'

interface LobbyPanelProps {
  room: RoomState
  actions: PrompterActions
}

export function LobbyPanel({ room, actions }: LobbyPanelProps) {
  const host = room.players.find((p) => p.isHost)
  const away = room.players.filter((p) => !p.isConnected)
  const tooFew = room.players.length < room.minPlayers

  return (
    <div className="lobby">
      <section className="lobby-invite">
        <p className="muted">Invite people with this code</p>
        <p className="big-code">{room.code}</p>
        <InviteLink basePath="/prompter" code={room.code} gameName="Prompter" />
        <p className="muted">
          {room.players.length} of {room.maxPlayers} players
        </p>
      </section>

      <section className="how-it-works">
        <h2 className="section-title">How it works</h2>
        {room.mode === 'Tournament' ? (
          <ol className="steps">
            <li>Everyone gets the same fighter theme and answers three questions, {room.maxAnswerWords} words or fewer each.</li>
            <li>An AI turns your answers into a ridiculous fighter, and paints it. Reroll once if you dare — it is final.</li>
            <li>Everyone presents their fighter, then the bracket is drawn at random.</li>
            <li>The AI writes each fight right up to the decisive moment. Everyone not in it votes on who won.</li>
            <li>A tied vote — or a two-player game, with nobody to vote — goes to the AI's own pick. No points — just a champion, and medals at the end.</li>
          </ol>
        ) : (
          <ol className="steps">
            <li>Everyone gets the same theme and answers three questions, {room.maxAnswerWords} words or fewer each.</li>
            <li>An AI turns your answers into the most absurd idea it can, and paints it.</li>
            <li>Do not like it? Reroll once — but the reroll is final, whatever comes out.</li>
            <li>Everyone presents their creation, one at a time.</li>
            <li>
              Vote for the best one that is not yours. {room.pointsPerVote} point per vote, and{' '}
              {room.winnerBonus} more for winning the round outright.
            </li>
          </ol>
        )}
      </section>

      <Settings room={room} actions={actions} />

      <section>
        <h2 className="section-title">Players</h2>
        <ul className="roster">
          {room.players.map((p, i) => (
            <li key={p.id} className={p.isConnected ? '' : 'away'} style={{ '--i': i } as CSSProperties}>
              <span className="roster-name">
                {p.name}
                {p.isHost && <span className="tag">host</span>}
                {p.isYou && <span className="tag">you</span>}
                {!p.isConnected && <span className="tag">away</span>}
              </span>
              {room.youAreHost && !p.isYou && (
                <button type="button" className="ghost" onClick={() => actions.kickPlayer(p.id)}>
                  Remove
                </button>
              )}
            </li>
          ))}
        </ul>
      </section>

      <section className="lobby-start">
        {room.youAreHost ? (
          <>
            {tooFew && (
              <ul className="requirements">
                <li>
                  {room.mode === 'Tournament'
                    ? `Needs at least ${room.minPlayers} players — with just two, the AI judges the fight.`
                    : `Needs at least ${room.minPlayers} players, so there is always someone else to vote for. Tournament works with two.`}
                </li>
              </ul>
            )}
            <button type="button" className="primary" onClick={actions.startGame}>
              Start the game
            </button>
          </>
        ) : (
          <p className="muted">Waiting for {host ? host.name : 'the host'} to start the game.</p>
        )}
        {away.length > 0 && (
          <p className="muted">
            Away: {away.map((p) => p.name).join(', ')}. The game cannot start until they are back
            {room.youAreHost ? ' or removed' : ''}.
          </p>
        )}
      </section>
    </div>
  )
}

function Settings({ room, actions }: LobbyPanelProps) {
  const editable = room.youAreHost

  // Rapid clicks would all compute from the same not-yet-updated server value, so step from a
  // local draft tied to the server value it was based on.
  const [draft, setDraft] = useState<{ basedOn: number; value: number } | null>(null)
  const rounds = draft !== null && draft.basedOn === room.totalRounds ? draft.value : room.totalRounds
  const step = (delta: number) => {
    const next = Math.min(room.maxRounds, Math.max(room.minRounds, rounds + delta))
    if (next === rounds) return
    setDraft({ basedOn: room.totalRounds, value: next })
    actions.setRounds(next)
  }

  const tournament = room.mode === 'Tournament'

  return (
    <section className="settings">
      <div className="setting">
        <span className="setting-label">Mode</span>
        <div className="segmented" role="radiogroup" aria-label="Game mode">
          {(['Ffa', 'Tournament'] as const).map((mode) => (
            <button
              key={mode}
              type="button"
              role="radio"
              aria-checked={room.mode === mode}
              className={room.mode === mode ? 'on' : ''}
              disabled={!editable}
              onClick={() => actions.setMode(mode)}
            >
              {mode === 'Ffa' ? 'FFA' : 'Tournament'}
            </button>
          ))}
        </div>
        <p className="setting-help">
          {tournament
            ? 'Build a fighter, then knock each other out in a bracket. Placements, not points.'
            : 'Everyone makes something, everyone votes. Points for every vote.'}
        </p>
      </div>
      <div className="setting">
        <span className="setting-label">{tournament ? 'Tournaments' : 'Rounds'}</span>
        <div className="stepper">
          <button
            type="button"
            disabled={!editable || rounds <= room.minRounds}
            onClick={() => step(-1)}
            aria-label={tournament ? 'Fewer tournaments' : 'Fewer rounds'}
          >
            −
          </button>
          <span className="stepper-value">{rounds}</span>
          <button
            type="button"
            disabled={!editable || rounds >= room.maxRounds}
            onClick={() => step(1)}
            aria-label={tournament ? 'More tournaments' : 'More rounds'}
          >
            +
          </button>
        </div>
        <p className="setting-help">
          {tournament
            ? 'A new fighter theme and a fresh bracket each time. Medals add up across them.'
            : 'A new theme every round. Each round, everyone presents once.'}
        </p>
      </div>
    </section>
  )
}
