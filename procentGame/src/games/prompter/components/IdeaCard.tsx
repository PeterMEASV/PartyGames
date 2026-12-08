import { imageSrc } from '../game/usePrompterConnection.ts'

interface IdeaCardProps {
  title: string | null
  description: string | null
  imageUrl: string | null
  answers?: string[]
  /** Shown in place of the picture while it is still being made. */
  pending?: string
  /** Shown in place of the picture when it never came out. */
  missing?: string
  byline?: string
  size?: 'large' | 'compact'
}

/** One creation: the picture, its name, the pitch, and the three answers it came from. */
export function IdeaCard({
  title,
  description,
  imageUrl,
  answers,
  pending,
  missing = 'No picture this time',
  byline,
  size = 'large',
}: IdeaCardProps) {
  return (
    <article className={`idea-card ${size}`}>
      <div className="idea-image">
        {imageUrl !== null ? (
          <img src={imageSrc(imageUrl)} alt={title ?? 'The idea, painted'} />
        ) : pending ? (
          <div className="idea-image-placeholder working">
            <span className="spinner" aria-hidden="true" />
            <span>{pending}</span>
          </div>
        ) : (
          <div className="idea-image-placeholder">
            <span>{missing}</span>
          </div>
        )}
      </div>

      <div className="idea-text">
        {byline && <span className="clue-label">{byline}</span>}
        {title && <h3 className="idea-title">{title}</h3>}
        {description && <p className="idea-description">{description}</p>}
        {answers && answers.length > 0 && (
          <ul className="idea-answers" aria-label="The answers">
            {answers.map((a, i) => (
              <li key={i}>{a}</li>
            ))}
          </ul>
        )}
      </div>
    </article>
  )
}
