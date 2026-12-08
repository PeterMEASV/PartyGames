import { InviteLink } from '../../../shared/InviteLink.tsx'
import { useState, type CSSProperties } from 'react'
import type { RoomState } from '../game/types.ts'
import type { GameActions } from '../game/useGameConnection.ts'

interface LobbyPanelProps {
  room: RoomState
  actions: GameActions
}

const TEAM_SIZE = 2

export function LobbyPanel({ room, actions }: LobbyPanelProps) {
  const host = room.players.find((p) => p.isHost)
  const away = room.players.filter((p) => !p.isConnected)

  return (
    <div className="lobby">
      <section className="lobby-invite">
        <p className="muted">Invite people with this code</p>
        <p className="big-code">{room.code}</p>
        <InviteLink basePath="/procent" code={room.code} gameName="Quick Procent" />
        <p className="muted">
          {room.players.length} of {room.maxPlayers} players
        </p>
      </section>

      <Settings room={room} actions={actions} />

      {room.mode === 'Teams' ? (
        <TeamBoard room={room} actions={actions} />
      ) : (
        <PlayerBoard room={room} actions={actions} />
      )}

      <section className="lobby-start">
        {room.youAreHost ? (
          <>
            <StartRequirements room={room} />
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

  // Rapid clicks would all compute from the same not-yet-updated server value and every one
  // would send the same number, so step from a local draft. The draft remembers which server
  // value it was based on and stops applying the moment the server moves off it.
  const [draft, setDraft] = useState<{ basedOn: number; value: number } | null>(null)
  const rounds = draft !== null && draft.basedOn === room.totalRounds ? draft.value : room.totalRounds
  const step = (delta: number) => {
    const next = Math.min(room.maxRounds, Math.max(room.minRounds, rounds + delta))
    if (next === rounds) return
    setDraft({ basedOn: room.totalRounds, value: next })
    actions.setRounds(next)
  }

  return (
    <section className="settings">
      <div className="setting">
        <span className="setting-label">Mode</span>
        <div className="segmented" role="radiogroup" aria-label="Game mode">
          <button
            type="button"
            role="radio"
            aria-checked={room.mode === 'FreeForAll'}
            className={room.mode === 'FreeForAll' ? 'on' : ''}
            disabled={!editable}
            onClick={() => actions.setMode('FreeForAll')}
          >
            Free-for-all
          </button>
          <button
            type="button"
            role="radio"
            aria-checked={room.mode === 'Teams'}
            className={room.mode === 'Teams' ? 'on' : ''}
            disabled={!editable}
            onClick={() => actions.setMode('Teams')}
          >
            Teams
          </button>
        </div>
        <p className="setting-help">
          {room.mode === 'FreeForAll'
            ? 'One clue giver, everyone else guesses. The clue giver rotates each round and earns the average of the guesses.'
            : 'Pairs compete. Every team gets the same theme and the same secret number; clues stay inside the team.'}
        </p>
      </div>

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
        {room.mode === 'FreeForAll' && room.players.length > 1 && (
          <p className="setting-help">
            {rounds % room.players.length === 0
              ? `Everyone gives the clue ${rounds / room.players.length} time${rounds / room.players.length === 1 ? '' : 's'}.`
              : `Not a multiple of ${room.players.length}, so some players will give one more clue than others.`}
          </p>
        )}
      </div>

      <div className="setting packs-setting">
        <span className="setting-label">Question packs</span>
        <PackGrid room={room} actions={actions} editable={editable} />
        <p className="setting-help">
          Each round draws from the packs that are on. Unhinged is the adult set — sex, drinking
          and bad decisions — and is off unless you switch it on.
        </p>
      </div>
    </section>
  )
}

function PackGrid({ room, actions, editable }: LobbyPanelProps & { editable: boolean }) {
  const enabledCount = room.packs.filter((p) => p.enabled).length
  const total = room.packs.reduce((sum, p) => (p.enabled ? sum + p.count : sum), 0)

  return (
    <>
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
              className={[
                'pack',
                pack.enabled ? 'on' : '',
                pack.id === 'unhinged' ? 'spicy' : '',
              ]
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
    </>
  )
}

function PlayerBoard({ room, actions }: LobbyPanelProps) {
  return (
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
  )
}

function TeamBoard({ room, actions }: LobbyPanelProps) {
  const me = room.players.find((p) => p.isYou)

  return (
    <section>
      <div className="section-head">
        <h2 className="section-title">Teams</h2>
        {room.youAreHost && (
          <button type="button" className="ghost" onClick={actions.shuffleTeams}>
            Shuffle
          </button>
        )}
      </div>

      <div className="team-grid">
        {room.teams.map((team, i) => {
          const members = team.memberIds
            .map((id) => room.players.find((p) => p.id === id))
            .filter((p) => p !== undefined)
          const mine = me?.teamId === team.id
          const hasRoom = members.length < TEAM_SIZE

          return (
            <div key={team.id} className={`team-card ${mine ? 'mine' : ''}`} style={{ '--i': i } as CSSProperties}>
              <div className="team-head">
                <strong>{team.name}</strong>
                {!mine && hasRoom && (
                  <button type="button" className="ghost" onClick={() => actions.chooseTeam(team.ordinal)}>
                    Join
                  </button>
                )}
              </div>
              <ul className="roster compact">
                {members.map((p) => (
                  <li key={p.id} className={p.isConnected ? '' : 'away'}>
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
                {hasRoom && <li className="empty-slot">open seat</li>}
              </ul>
            </div>
          )
        })}
      </div>
    </section>
  )
}

function StartRequirements({ room }: { room: RoomState }) {
  const n = room.players.length
  const problems: string[] = []

  if (n < 2) problems.push('Needs at least two players.')
  if (room.mode === 'Teams') {
    if (n < 4) problems.push('Teams needs at least four players.')
    else if (n % TEAM_SIZE !== 0) problems.push('Teams needs an even number of players.')
    const short = room.teams.find((t) => t.memberIds.length !== TEAM_SIZE)
    if (short && n >= 4 && n % TEAM_SIZE === 0) problems.push(`${short.name} needs two players.`)
  }

  if (problems.length === 0) return null

  return (
    <ul className="requirements">
      {problems.map((p) => (
        <li key={p}>{p}</li>
      ))}
    </ul>
  )
}
