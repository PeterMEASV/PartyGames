import { useState, type CSSProperties } from 'react'
import { Burst } from '../../../shared/Burst.tsx'
import { Count } from '../../../shared/Count.tsx'
import { Spectrum, type Marker } from './Spectrum.tsx'
import type { GroupResult, RoomState, RoundStatus, RoundView } from '../game/types.ts'
import type { GameActions } from '../game/useGameConnection.ts'

interface RoundPanelProps {
  room: RoomState
  actions: GameActions
}

/** A guess that lands this close gets the confetti. */
const BURST_AT = 92

/**
 * Which screens share one mounted body. Guessing and "locked in" are the same body so the
 * chosen value survives the lock; everything else remounts and plays its entrance.
 */
function bodyKey(status: RoundStatus): string {
  return status === 'NeedsGuess' || status === 'WaitingForOthers' ? 'guess' : status
}

export function RoundPanel({ room, actions }: RoundPanelProps) {
  const round = room.round
  if (round === null) {
    return null
  }

  return (
    <>
      {round.awaitingAbsent.length > 0 && round.yourStatus !== 'Revealed' && (
        <div className="away-notice">
          <span>
            Waiting on {round.awaitingAbsent.join(', ')}, who {round.awaitingAbsent.length === 1 ? 'is' : 'are'} away.
          </span>
          {room.youAreHost && (
            <button type="button" onClick={actions.skipAbsent}>
              Skip them
            </button>
          )}
        </div>
      )}
      <StatusBody key={`${round.number}-${bodyKey(round.yourStatus)}`} room={room} round={round} actions={actions} />
    </>
  )
}

interface BodyProps extends RoundPanelProps {
  round: RoundView
}

function StatusBody({ room, round, actions }: BodyProps) {
  switch (round.yourStatus) {
    case 'NeedsClue':
      return <ClueGiverBody round={round} actions={actions} />
    case 'WaitingForGuesses':
      return (
        <WaitingBody
          round={round}
          showSecret
          title="Your clue is out there"
          detail={`You said "${round.clue}". ${progress(round)}`}
        />
      )
    case 'WaitingForClue':
      return (
        <WaitingBody
          round={round}
          title={`${round.clueGiverName ?? 'The clue giver'} is looking at the number`}
          detail="One clue is coming your way. The number never left the server, so there is nothing to peek at."
        />
      )
    case 'NeedsGuess':
    case 'WaitingForOthers':
      return <GuesserBody round={round} actions={actions} />
    case 'SittingOut':
      return (
        <WaitingBody
          round={round}
          title="You are sitting this round out"
          detail={`Your team is short a player. ${progress(round)}`}
        />
      )
    case 'Revealed':
      return <RevealBody room={room} round={round} actions={actions} />
  }
}

function progress(round: RoundView): string {
  if (round.guessesExpected === 0) return ''
  return `${round.guessesIn} of ${round.guessesExpected} guesses in.`
}

/** Three breathing dots for anything that is waiting on someone else. */
function Dots() {
  return (
    <span className="dots" aria-hidden="true">
      <i />
      <i />
      <i />
    </span>
  )
}

function secretMarker(round: RoundView, label = 'Secret'): Marker[] {
  return round.secretValue === null ? [] : [{ value: round.secretValue, label, kind: 'secret' }]
}

function ClueGiverBody({ round, actions }: { round: RoundView; actions: GameActions }) {
  const [clue, setClue] = useState('')

  return (
    <div className="round-body">
      <p className="role-tag you-know">You have the number</p>
      <Spectrum theme={round.theme} markers={secretMarker(round)} />
      <form
        className="clue-form"
        onSubmit={(event) => {
          event.preventDefault()
          if (clue.trim().length > 0) actions.submitClue(clue)
        }}
      >
        <label className="field">
          <span>One clue that lands on that spot</span>
          <input
            value={clue}
            maxLength={60}
            placeholder="e.g. Stardew Valley"
            autoFocus
            onChange={(event) => setClue(event.target.value)}
          />
        </label>
        <button type="submit" className="primary" disabled={clue.trim().length === 0}>
          Send the clue
        </button>
      </form>
    </div>
  )
}

function GuesserBody({ round, actions }: { round: RoundView; actions: GameActions }) {
  const [guess, setGuess] = useState(50)
  const locked = round.yourStatus === 'WaitingForOthers'

  return (
    <div className="round-body">
      <p className="role-tag you-guess">You are guessing</p>

      <div className="clue-card">
        <span className="clue-label">
          {round.clueGiverName ? `${round.clueGiverName}'s clue` : 'The clue'}
        </span>
        <strong className="clue-text">{round.clue}</strong>
      </div>

      <Spectrum
        theme={round.theme}
        markers={[{ value: guess, label: locked ? 'Locked in' : 'Your guess', kind: 'you' }]}
        slider={{ value: guess, onChange: setGuess, disabled: locked }}
      />

      {locked ? (
        <p className="waiting muted">
          Locked in at {guess}. {progress(round)} <Dots />
        </p>
      ) : (
        <button type="button" className="primary" onClick={() => actions.submitGuess(guess)}>
          Lock in {guess}
        </button>
      )}
    </div>
  )
}

interface WaitingBodyProps {
  round: RoundView
  title: string
  detail: string
  showSecret?: boolean
}

function WaitingBody({ round, title, detail, showSecret = false }: WaitingBodyProps) {
  return (
    <div className="round-body">
      <Spectrum theme={round.theme} markers={showSecret ? secretMarker(round) : []} />
      <div className="waiting">
        <h2>
          {title} <Dots />
        </h2>
        <p className="muted">{detail}</p>
      </div>
    </div>
  )
}

function RevealBody({ room, round, actions }: BodyProps) {
  const results = round.results ?? []
  const actual = round.secretValue

  // Every real guess in the room goes on the bar, below it, so the answer stands alone above.
  const markers: Marker[] = actual === null ? [] : [{ value: actual, label: 'Actual', kind: 'secret' }]
  let best = 0
  for (const group of results) {
    for (const g of group.guesses) {
      best = Math.max(best, g.points)
      if (g.guess !== null) {
        markers.push({
          value: g.guess,
          label: room.mode === 'Teams' && group.teamName ? group.teamName : g.playerName,
          kind: g.isYou ? 'you' : 'guess',
          side: 'below',
        })
      }
    }
  }

  const last = round.number >= room.totalRounds

  return (
    <div className="round-body">
      <div className="reveal-stage">
        <Spectrum theme={round.theme} markers={markers} />
        {best >= BURST_AT && <Burst />}
      </div>

      <div className="results">
        {results.map((group, i) => (
          <GroupCard key={group.teamId ?? 'all'} group={group} mode={room.mode} actual={actual} index={i} />
        ))}
      </div>

      {room.youAreHost ? (
        <button type="button" className="primary" onClick={actions.nextRound}>
          {last ? 'See the final results' : `Round ${round.number + 1}`}
        </button>
      ) : (
        <p className="waiting muted">
          Waiting for the host to {last ? 'show the final results' : 'start the next round'} <Dots />
        </p>
      )}
    </div>
  )
}

interface GroupCardProps {
  group: GroupResult
  mode: RoomState['mode']
  actual: number | null
  index: number
}

function GroupCard({ group, mode, actual, index }: GroupCardProps) {
  const style = { '--i': index } as CSSProperties

  if (group.voided) {
    return (
      <div className="group-card voided" style={style}>
        <div className="group-head">
          <strong>{group.teamName ?? 'Everyone'}</strong>
          <span className="muted">sat this round out</span>
        </div>
      </div>
    )
  }

  return (
    <div className="group-card" style={style}>
      <div className="group-head">
        {mode === 'Teams' && <strong>{group.teamName}</strong>}
        <span className="group-clue">
          <span className="muted">{group.clueGiverName} said</span> “{group.clue}”
        </span>
        <span className="group-giver-points">
          {group.clueGiverBoosted && <span className="boost" title="Catch-up: behind most of the field, so points are multiplied">×1.5</span>}
          <Count value={group.clueGiverPoints} prefix="+" /> <span className="muted">for the clue</span>
        </span>
      </div>

      <ul className="guess-list">
        {group.guesses.map((g, i) => (
          <li key={g.playerId} className={g.isYou ? 'you' : ''} style={{ '--i': i } as CSSProperties}>
            <span className="guess-name">{g.playerName}</span>
            {g.guess === null ? (
              <span className="muted">skipped</span>
            ) : (
              <span className="guess-detail">
                guessed <strong>{g.guess}</strong>
                {actual !== null && g.distance !== null && (
                  <span className="muted">
                    {' '}
                    · off by {g.distance} · <em className={g.points >= BURST_AT ? 'verdict hot' : 'verdict'}>{g.verdict}</em>
                  </span>
                )}
              </span>
            )}
            <span className="guess-points">
              {g.boosted && <span className="boost" title="Catch-up: behind most of the field, so points are multiplied">×1.5</span>}
              <Count value={g.points} prefix="+" />
            </span>
          </li>
        ))}
      </ul>
    </div>
  )
}
