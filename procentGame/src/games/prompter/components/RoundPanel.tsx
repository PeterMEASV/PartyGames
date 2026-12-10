import { useState, type CSSProperties } from 'react'
import { IdeaCard } from './IdeaCard.tsx'
import { FightBody, TournamentRevealBody } from './TournamentPanel.tsx'
import { longestWord, wordCount } from '../game/answers.ts'
import { Burst } from '../../../shared/Burst.tsx'
import { Count } from '../../../shared/Count.tsx'
import { imageSrc, type PrompterActions } from '../game/usePrompterConnection.ts'
import type { MyEntryView, RoomState, RoundView } from '../game/types.ts'

interface RoundPanelProps {
  room: RoomState
  actions: PrompterActions
}

interface BodyProps extends RoundPanelProps {
  round: RoundView
}

export function RoundPanel({ room, actions }: RoundPanelProps) {
  const round = room.round
  if (round === null) return null

  const revealed = round.yourStatus === 'Revealed'

  return (
    <>
      {round.awaitingAbsent.length > 0 && !revealed && (
        <div className="away-notice">
          <span>
            Waiting on {round.awaitingAbsent.join(', ')}, who {round.awaitingAbsent.length === 1 ? 'is' : 'are'} away.
          </span>
        </div>
      )}
      <Body
        // Fresh local state (half-typed answers, say) for each round and stage.
        key={`${round.number}-${round.stage}-${revealed}`}
        room={room}
        round={round}
        actions={actions}
      />
      {room.youAreHost && !revealed && (
        <HostControls
          key={`${round.number}-${round.stage}-${round.presenterNumber}-${round.tournament?.fight?.id}-${round.tournament?.fight?.status}`}
          round={round}
          actions={actions}
        />
      )}
    </>
  )
}

function Body({ room, round, actions }: BodyProps) {
  switch (round.yourStatus) {
    case 'NeedsAnswers':
      return <AnswerBody room={room} round={round} actions={actions} />
    case 'Generating':
    case 'Reviewing':
    case 'Failed':
      return <EntryBody room={room} round={round} actions={actions} entry={round.yourEntry!} />
    case 'LockedIn':
      return <LockedInBody round={round} />
    case 'Presenting':
    case 'Watching':
      return <PresentingBody round={round} actions={actions} />
    case 'NeedsVote':
    case 'Voted':
    case 'NothingToVoteFor':
      return <VoteBody round={round} actions={actions} />
    case 'Fighting':
      return <FightBody room={room} round={round} actions={actions} />
    case 'Revealed':
      return round.mode === 'Tournament' ? (
        <TournamentRevealBody room={room} round={round} actions={actions} />
      ) : (
        <RevealBody room={room} round={round} actions={actions} />
      )
  }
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

function ThemeCard({ round }: { round: RoundView }) {
  return (
    <div className="prompt-card">
      <span className="clue-label">{round.mode === 'Tournament' ? 'Build a fighter' : "This round's theme"}</span>
      <strong className="prompt-text">{round.theme}</strong>
    </div>
  )
}

// --- creating ---------------------------------------------------------

interface AnswerFormProps {
  room: RoomState
  round: RoundView
  initial?: string[]
  submitLabel: string
  onSubmit: (answers: [string, string, string]) => void
}

/**
 * The three questions, each with a word counter that holds the line at the limit. Words are
 * counted the way the server counts them (see game/answers.ts), so gluing words together with
 * hyphens or CamelCase does not get round it, and one giant spaceless word is flagged.
 */
function AnswerForm({ room, round, initial, submitLabel, onSubmit }: AnswerFormProps) {
  const [answers, setAnswers] = useState<string[]>(() => initial ?? ['', '', ''])

  const limit = room.maxAnswerWords
  const tooLongWord = (a: string) => longestWord(a) > room.maxWordLength
  const valid = answers.every((a) => {
    const words = wordCount(a)
    return words > 0 && words <= limit && a.trim().length <= room.maxAnswerLength && !tooLongWord(a)
  })

  return (
    <form
      className="clue-form"
      onSubmit={(event) => {
        event.preventDefault()
        if (valid) onSubmit([answers[0].trim(), answers[1].trim(), answers[2].trim()])
      }}
    >
      {round.questions.map((question, i) => {
        const words = wordCount(answers[i])
        const full = words >= limit
        return (
          <label key={i} className="field">
            <span className="answer-label">
              <span>{question}</span>
              <span className={`word-count ${full ? 'full' : ''}`}>
                {words}/{limit} words
              </span>
            </span>
            <input
              type="text"
              value={answers[i]}
              maxLength={room.maxAnswerLength}
              autoFocus={i === 0}
              autoComplete="off"
              onChange={(event) => {
                const value = event.target.value
                // Hold the line at the limit: a keystroke (or paste) that would add a word past it
                // simply does not land. Edits that keep or lower the count always go through.
                if (wordCount(value) > limit && wordCount(value) > wordCount(answers[i])) return
                setAnswers((current) => current.map((a, j) => (j === i ? value : a)))
              }}
            />
            {tooLongWord(answers[i]) && (
              <span className="answer-warning">
                That is a very long word. Put spaces between your words — no more than {room.maxWordLength} letters each.
              </span>
            )}
          </label>
        )
      })}
      <button type="submit" className="primary" disabled={!valid}>
        {submitLabel}
      </button>
    </form>
  )
}

function AnswerBody({ room, round, actions }: BodyProps) {
  return (
    <div className="round-body">
      <ThemeCard round={round} />
      <p className="muted centered-text">
        Short and specific beats long and clever. {room.maxAnswerWords} words at most.
      </p>
      <AnswerForm room={room} round={round} submitLabel="Make it" onSubmit={actions.submitAnswers} />
    </div>
  )
}

interface EntryBodyProps extends BodyProps {
  entry: MyEntryView
}

/** Your own creation while it is being made, then yours to keep, reroll, or retry. */
function EntryBody({ room, round, actions, entry }: EntryBodyProps) {
  const [confirmingReroll, setConfirmingReroll] = useState(false)

  if (entry.status === 'Failed') {
    return (
      <div className="round-body">
        <ThemeCard round={round} />
        <div className="idea-failed">
          <h2>That one did not work</h2>
          <p className="muted">{entry.failure}</p>
          <button type="button" className="primary" onClick={actions.retry}>
            Try again with the same answers
          </button>
        </div>
        {entry.canEditAnswers && (
          <section>
            <h2 className="section-title">Or change your answers</h2>
            <AnswerForm
              room={room}
              round={round}
              initial={entry.answers}
              submitLabel="Try these instead"
              onSubmit={actions.submitAnswers}
            />
          </section>
        )}
      </div>
    )
  }

  const generating = entry.status === 'Generating'
  const pendingLabel = generating
    ? entry.pendingKind === 'ImageOnly'
      ? 'Painting it again…'
      : entry.rerolled
        ? 'Rerolling — no take-backs…'
        : 'Cooking up your idea…'
    : undefined

  return (
    <div className="round-body">
      <ThemeCard round={round} />

      {generating && entry.title === null ? (
        <IdeaCard title={null} description={null} imageUrl={null} answers={entry.answers} pending={pendingLabel} />
      ) : (
        <IdeaCard
          title={entry.title}
          description={entry.description}
          imageUrl={entry.imageUrl}
          answers={entry.answers}
          pending={pendingLabel}
          missing={entry.failure ?? 'No picture this time'}
        />
      )}

      {!generating && (
        <div className="entry-actions">
          {entry.canRetry && (
            <button type="button" onClick={actions.retry}>
              Try the picture again
            </button>
          )}

          {entry.canReroll &&
            (confirmingReroll ? (
              <div className="reroll-confirm">
                <p>
                  A reroll is <strong>final</strong>: whatever comes out next is what you present.
                </p>
                <div className="reroll-buttons">
                  <button type="button" className="danger" onClick={actions.reroll}>
                    Reroll it
                  </button>
                  <button type="button" className="ghost" onClick={() => setConfirmingReroll(false)}>
                    Keep this one
                  </button>
                </div>
              </div>
            ) : (
              <button type="button" onClick={() => setConfirmingReroll(true)}>
                Reroll (once)
              </button>
            ))}

          {entry.canLockIn && !confirmingReroll && (
            <button type="button" className="primary" onClick={actions.lockIn}>
              {entry.imageUrl === null ? 'Lock it in without a picture' : 'Lock it in'}
            </button>
          )}
        </div>
      )}

      {generating && (
        <p className="waiting muted">
          {round.lockedIn} of {round.players} locked in so far <Dots />
        </p>
      )}
    </div>
  )
}

function LockedInBody({ round }: { round: RoundView }) {
  return (
    <div className="round-body">
      <ThemeCard round={round} />
      <div className="waiting">
        <h2>
          Locked in <Dots />
        </h2>
        <p className="muted">
          {round.lockedIn} of {round.players} ready. Keep it to yourself — it goes up on screen soon.
        </p>
      </div>
    </div>
  )
}

// --- presenting -------------------------------------------------------

function PresentingBody({ round, actions }: { round: RoundView; actions: PrompterActions }) {
  const intro = round.presenterIntro
  if (intro === null) return null

  const yours = round.yourStatus === 'Presenting'
  const presenter = round.presenter
  if (presenter === null || !intro.shown) {
    return <PresenterIntroCard key={intro.playerId} round={round} actions={actions} yours={yours} />
  }

  const last = round.presenterNumber >= round.presenterCount

  return (
    <div className="round-body">
      <div className="presenting-head">
        <p className={`role-tag ${yours ? 'you-know' : ''}`}>
          {yours ? 'You are presenting' : `${presenter.playerName} is presenting`}
        </p>
        <span className="muted">
          {round.presenterNumber} of {round.presenterCount} · {round.theme}
        </span>
      </div>

      <IdeaCard
        key={presenter.playerId}
        title={presenter.title}
        description={presenter.description}
        imageUrl={presenter.imageUrl}
        answers={presenter.answers}
        byline={presenter.rerolled ? `${presenter.playerName} · rerolled` : presenter.playerName}
      />

      {yours ? (
        <>
          <p className="muted centered-text">Read it out, show it off, take a bow.</p>
          <button type="button" className="primary" onClick={actions.nextPresentation}>
            {last ? (round.mode === 'Tournament' ? 'Done — let them fight' : 'Done — on to the vote') : 'Done — next presenter'}
          </button>
        </>
      ) : (
        <p className="waiting muted">
          {presenter.playerName} moves on when they are done <Dots />
        </p>
      )}
    </div>
  )
}

/** "Ada's idea", up on everyone's screen until Ada is ready to show it. */
function PresenterIntroCard({ round, actions, yours }: { round: RoundView; actions: PrompterActions; yours: boolean }) {
  const intro = round.presenterIntro!
  const thing = round.mode === 'Tournament' ? 'fighter' : 'idea'

  return (
    <div className="round-body">
      <div className="presenter-intro">
        <span className="clue-label">
          {round.presenterNumber} of {round.presenterCount}
        </span>
        <h2 className="presenter-intro-title">{yours ? `Your ${thing}` : `${intro.playerName}'s ${thing}`}</h2>
        <span className="muted">{round.theme}</span>
      </div>

      {yours ? (
        <>
          <p className="muted centered-text">Everyone is watching. Show it when you are ready.</p>
          <button type="button" className="primary" onClick={actions.showPresentation}>
            Show it
          </button>
        </>
      ) : (
        <p className="waiting muted">
          Waiting for {intro.playerName} to show it <Dots />
        </p>
      )}
    </div>
  )
}

// --- voting -----------------------------------------------------------

function VoteBody({ round, actions }: { round: RoundView; actions: PrompterActions }) {
  const ideas = round.ideas ?? []
  const status = round.yourStatus

  return (
    <div className="round-body">
      <div className="final-head">
        <p className="role-tag">Vote</p>
        <h2 className="final-title">
          {status === 'NeedsVote' ? 'Which one was best?' : status === 'Voted' ? 'Your vote is in' : 'Sit this one out'}
        </h2>
        <p className="muted">
          {status === 'NothingToVoteFor'
            ? 'There is nothing here that is not yours to vote for.'
            : `${round.votesIn} of ${round.votesExpected} votes in. You cannot vote for your own.`}
        </p>
      </div>

      <ul className="idea-grid">
        {ideas.map((idea, i) => {
          const chosen = round.yourVote === idea.playerId
          return (
            <li
              key={idea.playerId}
              className={[idea.isYou ? 'you' : '', chosen ? 'chosen' : ''].filter(Boolean).join(' ')}
              style={{ '--i': i } as CSSProperties}
            >
              <IdeaCard
                title={idea.title}
                description={idea.description}
                imageUrl={idea.imageUrl}
                byline={idea.isYou ? `${idea.playerName} (you)` : idea.playerName}
                size="compact"
              />
              {status === 'NeedsVote' && !idea.isYou && (
                <button type="button" className="vote-button" onClick={() => actions.submitVote(idea.playerId)}>
                  Vote for this
                </button>
              )}
              {chosen && <span className="tag">your vote</span>}
            </li>
          )
        })}
      </ul>

      {status === 'Voted' && (
        <p className="waiting muted">
          Waiting for the rest <Dots />
        </p>
      )}
    </div>
  )
}

// --- reveal -----------------------------------------------------------

function RevealBody({ room, round, actions }: BodyProps) {
  const last = round.number >= room.totalRounds
  const results = round.results ?? []
  const youWon = results.some((r) => r.isWinner && r.isYou)

  return (
    <div className="round-body">
      <div className="reveal-stage">
        <div className="final-head">
          <p className="role-tag">Round {round.number} results</p>
          <h2 className="final-title">
            {round.winnerName ? `${round.winnerName} wins the round` : results.length > 0 ? 'A tie at the top' : 'Nothing to vote on'}
          </h2>
          <p className="muted">
            {round.winnerName
              ? `+${room.winnerBonus} bonus for winning outright.`
              : results.length > 0
                ? 'No outright winner, so no bonus this round.'
                : 'Nobody had an idea locked in.'}
          </p>
        </div>
        {youWon && <Burst />}
      </div>

      <ul className="result-list">
        {results.map((r, i) => (
          <li
            key={r.playerId}
            className={[r.isYou ? 'you' : '', r.isWinner ? 'winner' : ''].filter(Boolean).join(' ')}
            style={{ '--i': i } as CSSProperties}
          >
            {r.imageUrl !== null ? (
              <img className="result-thumb" src={imageSrc(r.imageUrl)} alt="" />
            ) : (
              <span className="result-thumb empty" aria-hidden="true" />
            )}
            <span className="result-who">
              <strong>{r.title}</strong>
              <span className="muted">
                {r.playerName}
                {r.votedBy.length > 0 ? ` · voted for by ${r.votedBy.join(', ')}` : ' · no votes'}
              </span>
            </span>
            <span className="guess-points">
              <Count value={r.points} prefix="+" />
            </span>
          </li>
        ))}
      </ul>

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

// --- host -------------------------------------------------------------

/** The host's way past whatever the room is stuck on. Each stage says what skipping means there. */
function HostControls({ round, actions }: { round: RoundView; actions: PrompterActions }) {
  const [confirming, setConfirming] = useState(false)

  let label: string
  let explain: string
  switch (round.stage) {
    case 'Creating':
      if (round.lockedIn >= round.players) return null
      label = 'Start presenting now'
      explain =
        round.mode === 'Tournament'
          ? 'Finished fighters are locked in as they are. Anyone still working sits this tournament out.'
          : 'Finished ideas are locked in as they are. Anyone still working sits this round out.'
      break
    case 'Presenting':
      if (round.yourStatus === 'Presenting') return null
      label = `Skip ${round.presenterIntro?.playerName ?? 'the presenter'}`
      explain =
        round.mode === 'Tournament'
          ? 'Moves on to the next presenter. Their fighter still fights.'
          : 'Moves on to the next presenter. Their idea stays in the vote.'
      break
    case 'Fighting': {
      const fight = round.tournament?.fight
      // Nobody to vote: the fight's own "Reveal the winner" button is the way on.
      if (!fight || fight.decided || (fight.status === 'Ready' && fight.votesExpected === 0)) return null
      if (fight.status === 'Ready') {
        label = 'Close the vote'
        explain = "Anyone who has not voted sits this fight out. A tied vote goes to the AI's pick."
      } else {
        label = 'Decide it without a fight'
        explain = 'Skips the story. With no votes and no AI pick, a coin decides who goes through.'
      }
      break
    }
    case 'Voting':
      label = 'Close the vote'
      explain = 'Anyone who has not voted yet sits this vote out.'
      break
  }

  return (
    <div className="host-controls">
      <span className="clue-label">Host</span>
      {confirming ? (
        <>
          <p className="muted">{explain}</p>
          <div className="reroll-buttons">
            <button
              type="button"
              className="danger"
              onClick={() => {
                setConfirming(false)
                actions.hostSkip()
              }}
            >
              {label}
            </button>
            <button type="button" className="ghost" onClick={() => setConfirming(false)}>
              Never mind
            </button>
          </div>
        </>
      ) : (
        <button type="button" className="ghost" onClick={() => setConfirming(true)}>
          {label}
        </button>
      )}
    </div>
  )
}
