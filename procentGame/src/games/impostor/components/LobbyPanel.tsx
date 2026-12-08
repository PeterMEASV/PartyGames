import { InviteLink } from '../../../shared/InviteLink.tsx'
import { useState, type CSSProperties } from 'react'
import type { RoomState } from '../game/types.ts'
import type { ImpostorActions } from '../game/useImpostorConnection.ts'

interface LobbyPanelProps {
  room: RoomState
  actions: ImpostorActions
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
        <InviteLink basePath="/impostor" code={room.code} gameName="The Impostor" />
        <p className="muted">
          {room.players.length} of {room.maxPlayers} players
        </p>
      </section>

      <section className="how-it-works">
        <h2 className="section-title">How it works</h2>
        <ol className="steps">
          <li>Everyone gets the same question — except one of you, picked fresh at random each round.</li>
          <li>The impostor only sees what shape the answer takes, and has to bluff.</li>
          <li>All the answers go up at once. The question is revealed to everyone, including the impostor.</li>
          <li>Vote. Spot them for 100; get away with it for 100, plus 25 for everyone you fooled.</li>
        </ol>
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
                  Needs at least {room.minPlayers} players — one to be in the dark and two to argue
                  about it.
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

  const enabledCount = room.packs.filter((p) => p.enabled).length
  const total = room.packs.reduce((sum, p) => (p.enabled ? sum + p.count : sum), 0)

  return (
    <section className="settings">
      <div className="setting">
        <span className="setting-label">Rounds</span>
        <div className="stepper">
          <button
            type="button"
            disabled={!editable || rounds <= room.minRounds}
            onClick={() => step(-1)}
            aria-label="Fewer rounds"
          >
            −
          </button>
          <span className="stepper-value">{rounds}</span>
          <button
            type="button"
            disabled={!editable || rounds >= room.maxRounds}
            onClick={() => step(1)}
            aria-label="More rounds"
          >
            +
          </button>
        </div>
        <p className="setting-help">The impostor is drawn fresh every round, so anyone can get it twice.</p>
      </div>

      <div className="setting packs-setting">
        <span className="setting-label">Question packs</span>
        <div className="pack-grid" role="group" aria-label="Question packs">
          {room.packs.map((pack, i) => {
            const lastOne = pack.enabled && enabledCount === 1
            return (
              <button
                key={pack.id}
                type="button"
                role="switch"
                aria-checked={pack.enabled}
                title={lastOne ? 'Keep at least one pack on' : pack.description}
                className={['pack', pack.enabled ? 'on' : '', pack.id === 'unhinged' ? 'spicy' : '']
                  .filter(Boolean)
                  .join(' ')}
                style={{ '--i': i } as CSSProperties}
                disabled={!editable || lastOne}
                onClick={() => actions.setPack(pack.id, !pack.enabled)}
              >
                <span className="pack-name">{pack.name}</span>
                <span className="pack-count">{pack.count}</span>
              </button>
            )
          })}
        </div>
        <p className="setting-help">
          {enabledCount} of {room.packs.length} packs on · {total} questions in the draw.
        </p>
      </div>
    </section>
  )
}
