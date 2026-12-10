import { useEffect, useState, type CSSProperties } from 'react'
import { Bracket } from './Bracket.tsx'
import { Gallery } from './Gallery.tsx'
import { Burst } from '../../../shared/Burst.tsx'
import { imageSrc, type PrompterActions } from '../game/usePrompterConnection.ts'
import type { FightView, FighterView, RoomState, RoundView, TournamentView } from '../game/types.ts'

interface TournamentBodyProps {
  room: RoomState
  round: RoundView
  actions: PrompterActions
}

const MEDALS: Record<number, string> = { 1: '🥇', 2: '🥈', 3: '🥉' }

function medal(place: number): string {
  return MEDALS[place] ?? `${place}th`
}

function Dots() {
  return (
    <span className="dots" aria-hidden="true">
      <i />
      <i />
      <i />
    </span>
  )
}

// --- the fight on screen -------------------------------------------------

/** How long the clash screen holds before the fight itself comes up. */
const CLASH_MS = 3200

export function FightBody({ room, round, actions }: TournamentBodyProps) {
  const tournament = round.tournament
  const fight = tournament?.fight ?? null

  if (tournament?.overview) {
    return <OverviewBody room={room} tournament={tournament} actions={actions} />
  }

  if (tournament === null || fight === null) {
    return (
      <div className="round-body">
        <p className="waiting muted">
          Setting up the next fight <Dots />
        </p>
        {tournament && <Bracket tournament={tournament} />}
      </div>
    )
  }

  // A fresh clash for each fight.
  return <FightScreen key={fight.id} room={room} round={round} tournament={tournament} fight={fight} actions={actions} />
}

/** Between bracket rounds (and before the first): where everyone stands, and who is up next. */
function OverviewBody({ room, tournament, actions }: { room: RoomState; tournament: TournamentView; actions: PrompterActions }) {
  const started = tournament.bracket.some((r) => r.matches.some((m) => m.decided && !m.walkover))
  const next = tournament.nextRoundName ?? 'next round'

  return (
    <div className="round-body">
      <div className="final-head">
        <p className="role-tag">{started ? 'Bracket' : 'The draw'}</p>
        <h2 className="final-title">{started ? `Up next: ${next}` : `${tournament.fighters.length} fighters enter`}</h2>
        <p className="muted">{started ? 'Here is where everyone stands.' : 'Drawn at random. Only one walks out champion.'}</p>
      </div>

      <Bracket tournament={tournament} title={null} />

      {room.youAreHost ? (
        <button type="button" className="primary" onClick={actions.startBracketRound}>
          {started ? `Start the ${next.toLowerCase()}` : 'Let the fights begin'}
        </button>
      ) : (
        <p className="waiting muted">
          Waiting for the host to start the {started ? next.toLowerCase() : 'tournament'} <Dots />
        </p>
      )}
    </div>
  )
}

/** Both fighters slam in from either side. Holds while the fight is still being written. */
function Clash({ fight }: { fight: FightView }) {
  return (
    <div className="clash" role="status" aria-label={`${fight.stage}: ${fight.a?.playerName} versus ${fight.b?.playerName}`}>
      <span className="clash-stage">{fight.stage}</span>
      <div className="clash-arena">
        <ClashSide fighter={fight.a} side="left" />
        <span className="clash-vs" aria-hidden="true">
          VS
        </span>
        <ClashSide fighter={fight.b} side="right" />
      </div>
      {fight.status === 'Generating' && (
        <p className="waiting muted">
          The commentator is warming up <Dots />
        </p>
      )}
    </div>
  )
}

function ClashSide({ fighter, side }: { fighter: FighterView | null; side: 'left' | 'right' }) {
  return (
    <div className={`clash-side ${side}`}>
      {fighter?.imageUrl ? (
        <img className="clash-image" src={imageSrc(fighter.imageUrl)} alt="" />
      ) : (
        <span className="clash-image empty" aria-hidden="true" />
      )}
      <strong className="clash-title">{fighter?.title}</strong>
      <span className="muted">
        {fighter?.playerName}
        {fighter?.isYou ? ' (you)' : ''}
      </span>
    </div>
  )
}

function FightScreen({
  room,
  round,
  tournament,
  fight,
  actions,
}: TournamentBodyProps & { tournament: TournamentView; fight: FightView }) {
  // Coming back to a fight that is already decided (a reload, say) skips straight past the clash.
  const [clashing, setClashing] = useState(!fight.decided)

  useEffect(() => {
    if (!clashing) return
    const timer = setTimeout(() => setClashing(false), CLASH_MS)
    return () => clearTimeout(timer)
  }, [clashing])

  if (clashing || (fight.status === 'Generating' && !fight.decided)) {
    return (
      <div className="round-body">
        <Clash fight={fight} />
      </div>
    )
  }

  return (
    <div className="round-body">
      <div className="presenting-head">
        <p className={`role-tag ${fight.youAreFighting ? 'you-know' : ''}`}>{fight.stage}</p>
        <span className="muted">{round.theme}</span>
      </div>

      <div className="fight-corners">
        <Corner fight={fight} fighter={fight.a} votes={fight.votesA} actions={actions} />
        <span className="versus" aria-hidden="true">
          VS
        </span>
        <Corner fight={fight} fighter={fight.b} votes={fight.votesB} actions={actions} />
      </div>

      <FightStory fight={fight} />

      {fight.decided ? (
        <FightResult room={room} fight={fight} actions={actions} />
      ) : fight.status === 'Failed' ? (
        <div className="idea-failed">
          <h2>The fight did not get written</h2>
          <p className="muted">{fight.failure}</p>
          {room.youAreHost ? (
            <button type="button" className="primary" onClick={actions.retryFight}>
              Write it again
            </button>
          ) : (
            <p className="muted">The host can have another go.</p>
          )}
        </div>
      ) : fight.votesExpected === 0 ? (
        <div className="reveal-stage">
          <p className="muted centered-text">Nobody is left to vote, so the AI is the judge.</p>
          {room.youAreHost ? (
            <button type="button" className="primary" onClick={actions.hostSkip}>
              Reveal the winner
            </button>
          ) : (
            <p className="waiting muted">
              Read it out — the host reveals the winner <Dots />
            </p>
          )}
        </div>
      ) : (
        <p className="waiting muted">
          {fight.youAreFighting
            ? 'You are in this one — the room decides who won.'
            : fight.canVote
              ? 'Read it out, then vote: who won?'
              : 'Your vote is in.'}{' '}
          {fight.votesIn} of {fight.votesExpected} votes in.
        </p>
      )}

      <Bracket tournament={tournament} />
    </div>
  )
}

function Corner({
  fight,
  fighter,
  votes,
  actions,
}: {
  fight: FightView
  fighter: FighterView | null
  votes: number | null
  actions: PrompterActions
}) {
  if (fighter === null) return <div className="corner empty" />

  const won = fight.decided && fight.winnerId === fighter.playerId
  const lost = fight.decided && !won
  const picked = fight.yourPick === fighter.playerId
  const classes = ['corner', won ? 'won' : '', lost ? 'lost' : '', picked ? 'chosen' : ''].filter(Boolean).join(' ')

  return (
    <div className={classes}>
      {fighter.imageUrl !== null ? (
        <img className="corner-image" src={imageSrc(fighter.imageUrl)} alt="" />
      ) : (
        <span className="corner-image empty" aria-hidden="true" />
      )}
      <strong className="corner-title">{fighter.title}</strong>
      <span className="muted">
        {fighter.playerName}
        {fighter.isYou ? ' (you)' : ''}
      </span>
      {fight.canVote && (
        <button type="button" className="vote-button" onClick={() => actions.submitFightVote(fighter.playerId)}>
          {fighter.title.length > 0 && fighter.title.length <= 24 ? `${fighter.title} won` : 'This one won'}
        </button>
      )}
      {picked && !fight.decided && <span className="tag">your vote</span>}
      {votes !== null && (
        <span className="corner-votes">
          {votes} {votes === 1 ? 'vote' : 'votes'}
        </span>
      )}
    </div>
  )
}

function FightStory({ fight }: { fight: FightView }) {
  if (fight.status === 'Failed' && fight.story === null) return null

  return (
    <article className="idea-card fight-card">
      <div className="idea-image">
        {fight.imageUrl !== null ? (
          <img src={imageSrc(fight.imageUrl)} alt={fight.title ?? 'The fight, painted'} />
        ) : fight.status === 'Generating' ? (
          <div className="idea-image-placeholder working">
            <span className="spinner" aria-hidden="true" />
            <span>Writing the fight…</span>
          </div>
        ) : (
          <div className="idea-image-placeholder">
            <span>No picture of this one</span>
          </div>
        )}
      </div>
      {fight.story !== null && (
        <div className="idea-text">
          {fight.title && <h3 className="idea-title">{fight.title}</h3>}
          <p className="idea-description">{fight.story}</p>
        </div>
      )}
    </article>
  )
}

function FightResult({ room, fight, actions }: { room: RoomState; fight: FightView; actions: PrompterActions }) {
  const youWon = fight.youAreFighting && fight.winnerId === room.yourId
  const aiAgreed = fight.aiPickId !== null && fight.aiPickId === fight.winnerId

  let how: string
  if (fight.story === null) how = 'No fight was written, so a coin decided it.'
  else if (fight.votesExpected === 0 && fight.aiPickId !== null) how = 'Judged by the AI.'
  else if (fight.tieBreak && fight.aiPickId !== null) how = 'The vote was tied, so the AI’s pick decides.'
  else if (fight.tieBreak) how = 'The vote was tied and the AI had no pick, so a coin decided it.'
  else how = `The room has spoken, ${fight.votesA ?? 0}–${fight.votesB ?? 0}.`

  return (
    <div className="reveal-stage">
      <div className="final-head">
        <p className="role-tag">Decided</p>
        <h2 className="final-title">{fight.winnerName} wins</h2>
        <p className="muted">{how}</p>
        {fight.verdict && fight.aiPickName && (
          <p className="verdict">
            <span className="clue-label">
              The AI {aiAgreed ? 'agrees' : 'would have picked'} {fight.aiPickName}
            </span>
            <span>{fight.verdict}</span>
          </p>
        )}
      </div>
      {youWon && <Burst />}

      {room.youAreHost ? (
        <button type="button" className="primary" onClick={actions.nextFight}>
          Next
        </button>
      ) : (
        <p className="waiting muted">
          Waiting for the host to move on <Dots />
        </p>
      )}
    </div>
  )
}

// --- the end of one tournament -----------------------------------------------

export function TournamentRevealBody({ room, round, actions }: TournamentBodyProps) {
  const last = round.number >= room.totalRounds
  const placements = round.tournament?.placements ?? []
  const champion = placements.find((p) => p.place === 1)
  const youWon = champion?.isYou ?? false

  return (
    <div className="round-body">
      <div className="reveal-stage">
        <div className="final-head">
          <p className="role-tag">Tournament {round.number} results</p>
          <h2 className="final-title">{champion ? `${champion.playerName} is the champion` : 'Nobody made it through'}</h2>
          <p className="muted">{champion?.title ?? round.theme}</p>
        </div>
        {youWon && <Burst />}
      </div>

      <ul className="result-list">
        {placements.map((p, i) => (
          <li
            key={p.playerId}
            className={[p.isYou ? 'you' : '', p.place === 1 ? 'winner' : ''].filter(Boolean).join(' ')}
            style={{ '--i': i } as CSSProperties}
          >
            {p.imageUrl !== null ? (
              <img className="result-thumb" src={imageSrc(p.imageUrl)} alt="" />
            ) : (
              <span className="result-thumb empty" aria-hidden="true" />
            )}
            <span className="result-who">
              <strong>{p.title ?? p.playerName}</strong>
              <span className="muted">{p.playerName}</span>
            </span>
            <span className="placement">{medal(p.place)}</span>
          </li>
        ))}
      </ul>

      {round.tournament && <Bracket tournament={round.tournament} />}

      {room.youAreHost ? (
        <button type="button" className="primary" onClick={actions.nextRound}>
          {last ? 'See the medal table' : `Tournament ${round.number + 1}`}
        </button>
      ) : (
        <p className="waiting muted">
          Waiting for the host to {last ? 'show the medal table' : 'start the next tournament'} <Dots />
        </p>
      )}
    </div>
  )
}

// --- the end of the game -------------------------------------------------

export function MedalTable({ room, actions }: { room: RoomState; actions: PrompterActions }) {
  const medals = room.medals ?? []
  const champions = room.champions ?? []
  const top = medals.filter((m) => m.rank === 1)
  const nobody = medals.every((m) => m.golds + m.silvers + m.bronzes === 0)

  return (
    <div className="round-body">
      <div className="final-head">
        <p className="role-tag">Medal table</p>
        <h2 className="final-title">
          {nobody ? 'No medals handed out' : top.length > 1 ? 'A tie at the top' : `${top[0]?.name} rules the arena`}
        </h2>
        <p className="muted">
          {room.totalRounds} {room.totalRounds === 1 ? 'tournament' : 'tournaments'} of questionable violence
        </p>
      </div>

      <ol className="leaderboard">
        {medals.map((m, i) => (
          <li
            key={m.name}
            className={[m.isYou ? 'you' : '', m.rank === 1 && !nobody ? 'top' : ''].filter(Boolean).join(' ')}
            style={{ '--i': i } as CSSProperties}
          >
            <span className="lb-rank">{m.rank}</span>
            <span className="lb-who">
              <strong>{m.name}</strong>
            </span>
            <span className="medal-counts" aria-label={`${m.golds} gold, ${m.silvers} silver, ${m.bronzes} bronze`}>
              <span className={m.golds ? '' : 'none'}>🥇 {m.golds}</span>
              <span className={m.silvers ? '' : 'none'}>🥈 {m.silvers}</span>
              <span className={m.bronzes ? '' : 'none'}>🥉 {m.bronzes}</span>
            </span>
          </li>
        ))}
      </ol>

      {champions.length > 0 && (
        <section>
          <h2 className="section-title">Champions</h2>
          <ul className="champions">
            {champions.map((c) => (
              <li key={c.round}>
                <span className="muted">
                  {c.round}. {c.theme}
                </span>
                <strong>{c.name}</strong>
              </li>
            ))}
          </ul>
        </section>
      )}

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
