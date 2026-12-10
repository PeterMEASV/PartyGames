import { useCallback, useState } from 'react'
import { Modal } from './Modal.tsx'
import { imageSrc } from '../game/usePrompterConnection.ts'
import type { BracketMatch, BracketSide, FightRecap, FighterView, TournamentView } from '../game/types.ts'

interface BracketProps {
  tournament: TournamentView
  title?: string | null
}

/**
 * The bracket, round by round. Once the tournament is over, every fight in it opens: both
 * fighters as they were made, and the fight itself.
 */
export function Bracket({ tournament, title = 'Bracket' }: BracketProps) {
  const [openId, setOpenId] = useState<number | null>(null)
  const close = useCallback(() => setOpenId(null), [])

  if (tournament.bracket.length === 0) return null

  const recaps = tournament.recaps ?? []
  const open = recaps.find((r) => r.id === openId) ?? null
  const onOpen = recaps.length > 0 ? setOpenId : undefined

  return (
    <section className="bracket-wrap">
      {title && <h2 className="section-title">{title}</h2>}
      {onOpen && <p className="muted bracket-hint">Tap a fight to see it again.</p>}
      <div className="bracket">
        {tournament.bracket.map((r) => (
          <div key={r.name} className="bracket-round">
            <span className="clue-label">{r.name}</span>
            {r.matches.map((m, i) => (
              <MatchBox key={i} match={m} onOpen={onOpen} />
            ))}
          </div>
        ))}
        {tournament.thirdPlace && (
          <div className="bracket-round">
            <span className="clue-label">Third place</span>
            <MatchBox match={tournament.thirdPlace} onOpen={onOpen} />
          </div>
        )}
      </div>

      {open && (
        <Modal label={open.title ?? open.stage} onClose={close}>
          <FightRecapView recap={open} />
        </Modal>
      )}
    </section>
  )
}

function MatchBox({ match, onOpen }: { match: BracketMatch; onOpen?: (id: number) => void }) {
  const className = ['bracket-match', match.isCurrent ? 'current' : ''].filter(Boolean).join(' ')
  const sides = (
    <>
      <SideLine side={match.a} match={match} />
      <SideLine side={match.b} match={match} />
    </>
  )

  if (onOpen && match.recapId !== null) {
    const recapId = match.recapId
    return (
      <button
        type="button"
        className={`${className} openable`}
        onClick={() => onOpen(recapId)}
        aria-label={`See ${match.a.name ?? 'this'} versus ${match.b.name ?? 'that'}`}
      >
        {sides}
      </button>
    )
  }

  return <div className={className}>{sides}</div>
}

function SideLine({ side, match }: { side: BracketSide; match: BracketMatch }) {
  if (!side.known) return <span className="bracket-side tbd">—</span>
  if (side.playerId === null) return <span className="bracket-side bye">bye</span>

  const won = match.decided && match.winnerId === side.playerId
  const lost = match.decided && !won
  return (
    <span className={['bracket-side', won ? 'won' : '', lost ? 'lost' : ''].filter(Boolean).join(' ')}>
      {side.name}
      {won && match.walkover && <span className="muted"> · through</span>}
    </span>
  )
}

/** A fight, looked back on: who went in, what happened, and how it was called. */
function FightRecapView({ recap }: { recap: FightRecap }) {
  const tied = recap.votesA === recap.votesB

  return (
    <div className="recap">
      <div className="final-head">
        <p className="role-tag">{recap.stage}</p>
        {recap.title && <h2 className="final-title">{recap.title}</h2>}
      </div>

      <div className="recap-fighters">
        <RecapFighter fighter={recap.a} won={recap.winnerId === recap.a.playerId} votes={recap.votesA} />
        <span className="versus" aria-hidden="true">
          VS
        </span>
        <RecapFighter fighter={recap.b} won={recap.winnerId === recap.b.playerId} votes={recap.votesB} />
      </div>

      {(recap.imageUrl || recap.story) && (
        <article className="idea-card fight-card">
          {recap.imageUrl && (
            <div className="idea-image">
              <img src={imageSrc(recap.imageUrl)} alt={recap.title ?? 'The fight, painted'} />
            </div>
          )}
          {recap.story && (
            <div className="idea-text">
              <p className="idea-description">{recap.story}</p>
            </div>
          )}
        </article>
      )}

      <div className="final-head">
        <h3 className="final-title recap-result">{recap.winnerName ? `${recap.winnerName} won` : 'Nobody went through'}</h3>
        <p className="muted">
          {recap.story === null
            ? 'No fight made it on screen — a coin, or a walkout, decided it.'
            : recap.votesA + recap.votesB === 0
              ? 'Judged by the AI.'
              : tied
                ? `Tied ${recap.votesA}–${recap.votesB}, so the AI's pick decided it.`
                : `The room voted ${recap.votesA}–${recap.votesB}.`}
        </p>
        {recap.verdict && recap.aiPickName && (
          <p className="verdict">
            <span className="clue-label">The AI picked {recap.aiPickName}</span>
            <span>{recap.verdict}</span>
          </p>
        )}
      </div>
    </div>
  )
}

function RecapFighter({ fighter, won, votes }: { fighter: FighterView; won: boolean; votes: number }) {
  return (
    <div className={['corner', won ? 'won' : 'lost-soft'].join(' ')}>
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
      {fighter.description && <p className="recap-description">{fighter.description}</p>}
      <span className="corner-votes">
        {won ? 'Winner · ' : ''}
        {votes} {votes === 1 ? 'vote' : 'votes'}
      </span>
    </div>
  )
}
