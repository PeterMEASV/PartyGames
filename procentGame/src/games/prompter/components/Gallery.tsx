import { useCallback, useState, type CSSProperties } from 'react'
import { Bracket } from './Bracket.tsx'
import { IdeaCard } from './IdeaCard.tsx'
import { Modal } from './Modal.tsx'
import type { GalleryRound, RoomState } from '../game/types.ts'

/** A picture to open large: an idea, or a tournament fighter. */
interface Opened {
  title: string
  description: string | null
  imageUrl: string | null
  answers?: string[]
  byline: string
}

/** Everything the game made, round by round, once it is over. */
export function Gallery({ room }: { room: RoomState }) {
  const rounds = room.gallery ?? []
  const [open, setOpen] = useState<Opened | null>(null)
  const close = useCallback(() => setOpen(null), [])

  if (rounds.length === 0) return null

  return (
    <section className="gallery">
      <h2 className="section-title">Everything you made</h2>
      {rounds.map((round) => (
        <GalleryRoundView key={round.number} round={round} onOpen={setOpen} />
      ))}

      {open && (
        <Modal label={open.title} onClose={close}>
          <IdeaCard
            title={open.title}
            description={open.description}
            imageUrl={open.imageUrl}
            answers={open.answers}
            byline={open.byline}
          />
        </Modal>
      )}
    </section>
  )
}

function GalleryRoundView({ round, onOpen }: { round: GalleryRound; onOpen: (opened: Opened) => void }) {
  const tournament = round.tournament
  const unit = round.mode === 'Tournament' ? 'Tournament' : 'Round'

  const items: Opened[] = tournament
    ? tournament.fighters.map((f) => ({
        title: f.title,
        description: f.description,
        imageUrl: f.imageUrl,
        byline: f.isYou ? `${f.playerName} (you)` : f.playerName,
      }))
    : round.ideas.map((idea) => ({
        title: idea.title,
        description: idea.description,
        imageUrl: idea.imageUrl,
        answers: idea.answers,
        byline: idea.isYou ? `${idea.playerName} (you)` : idea.playerName,
      }))

  return (
    <div className="gallery-round">
      <h3 className="gallery-round-title">
        <span className="clue-label">
          {unit} {round.number}
        </span>
        {round.theme}
      </h3>

      {tournament && <Bracket tournament={tournament} title={null} />}

      {items.length > 0 ? (
        <ul className="gallery-grid">
          {items.map((item, i) => (
            <li key={i} style={{ '--i': i } as CSSProperties}>
              <button type="button" className="gallery-item" onClick={() => onOpen(item)} aria-label={`Open ${item.title}`}>
                <IdeaCard title={item.title} description={null} imageUrl={item.imageUrl} byline={item.byline} size="compact" />
              </button>
            </li>
          ))}
        </ul>
      ) : (
        <p className="muted">Nothing went up on screen this round.</p>
      )}
    </div>
  )
}
