import { useState, type CSSProperties } from 'react'
import { AnswerInput } from './AnswerInput.tsx'
import { isComplete } from '../game/answers.ts'
import { Burst } from '../../../shared/Burst.tsx'
import { Count } from '../../../shared/Count.tsx'
import type { RoomState, RoundView } from '../game/types.ts'
import type { ImpostorActions } from '../game/useImpostorConnection.ts'

interface RoundPanelProps {
  room: RoomState
  actions: ImpostorActions
}

export function RoundPanel({ room, actions }: RoundPanelProps) {
  const round = room.round
  if (round === null) return null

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
      <Body key={`${round.number}-${round.stage}-${round.yourStatus === 'Revealed'}`} room={room} round={round} actions={actions} />
    </>
  )
}

interface BodyProps extends RoundPanelProps {
  round: RoundView
}

function Body({ room, round, actions }: BodyProps) {
  switch (round.yourStatus) {
    case 'NeedsAnswer':
      return <AnswerBody room={room} round={round} actions={actions} />
    case 'WaitingForAnswers':
      return <WaitingForAnswers round={round} />
    case 'NeedsVote':
    case 'WaitingForVotes':
      return <VoteBody room={room} round={round} actions={actions} />
    case 'Revealed':
      return <RevealBody room={room} round={round} actions={actions} />
    case 'Voided':
      return <VoidedBody room={room} actions={actions} />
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

/** The question, or — if you are the impostor and still answering — the hole where it should be. */
function PromptCard({ round }: { round: RoundView }) {
  if (round.prompt === null) {
    return (
      <div className="prompt-card blind">
        <span className="clue-label">The question</span>
        <strong className="prompt-text redacted">
          You do not get to see this one
        </strong>
        <span className="muted">Answer with {round.answerHint} and hope nobody notices.</span>
      </div>
    )
  }

  return (
    <div className="prompt-card">
      <span className="clue-label">{round.packName}</span>
      <strong className="prompt-text">{round.prompt}</strong>
    </div>
  )
}

function AnswerBody({ room, round, actions }: BodyProps) {
  const [answer, setAnswer] = useState('')
  const ready = isComplete(round.answerFormat, round.emojiCount, answer)

  return (
    <div className="round-body">
      {round.youAreImpostor ? (
        <p className="role-tag impostor">You are the impostor</p>
      ) : (
        <p className="role-tag">Everyone answers</p>
      )}

      <PromptCard round={round} />

      <form
        className="clue-form"
        onSubmit={(event) => {
          event.preventDefault()
          if (ready) actions.submitAnswer(answer)
        }}
      >
        <div className="field">
          <span>Your answer — {round.answerHint}</span>
          <AnswerInput
            format={round.answerFormat}
            emojiCount={round.emojiCount}
            placeholder={round.answerPlaceholder}
            players={room.players}
            value={answer}
            onChange={setAnswer}
          />
        </div>
        <button type="submit" className="primary" disabled={!ready}>
          Lock in my answer
        </button>
      </form>
    </div>
  )
}

function WaitingForAnswers({ round }: { round: RoundView }) {
  return (
    <div className="round-body">
      {round.youAreImpostor && <p className="role-tag impostor">You are the impostor</p>}
      <PromptCard round={round} />
      <div className="waiting">
        <h2>
          Answer locked in <Dots />
        </h2>
        <p className="muted">
          {round.answersIn} of {round.answersExpected} answers in. They all go up at once.
        </p>
      </div>
    </div>
  )
}

function VoteBody({ room, round, actions }: BodyProps) {
  const locked = round.yourStatus === 'WaitingForVotes'
  const answers = round.answers ?? []

  return (
    <div className="round-body">
      {round.youAreImpostor && <p className="role-tag impostor">You are the impostor — hold your nerve</p>}

      <PromptCard round={round} />

      <section>
        <h2 className="section-title">Everyone said</h2>
        <ul className="answer-list">
          {answers.map((a, i) => (
            <li key={a.playerId} className={a.isYou ? 'you' : ''} style={{ '--i': i } as CSSProperties}>
              <span className="answer-name">{a.playerName}</span>
              <span className="answer-text">{a.skipped ? <em className="muted">was away</em> : a.text}</span>
            </li>
          ))}
        </ul>
      </section>

      <section>
        <h2 className="section-title">{locked ? 'Your vote is in' : 'Who was faking it?'}</h2>
        {locked ? (
          <p className="waiting muted">
            {round.votesIn} of {round.votesExpected} votes in <Dots />
          </p>
        ) : (
          <div className="vote-grid">
            {room.players
              .filter((p) => !p.isYou)
              .map((p, i) => (
                <button
                  key={p.id}
                  type="button"
                  className="vote-button"
                  style={{ '--i': i } as CSSProperties}
                  onClick={() => actions.submitVote(p.id)}
                >
                  {p.name}
                </button>
              ))}
          </div>
        )}
      </section>
    </div>
  )
}

function RevealBody({ room, round, actions }: BodyProps) {
  const last = round.number >= room.totalRounds
  const youWereImpostor = round.impostorId === room.yourId
  const gotAway = round.caught === false

  // A burst when the room lands it, or when the impostor gets clean away.
  const celebrate = youWereImpostor ? gotAway : round.caught === true

  return (
    <div className="round-body">
      <div className="reveal-stage">
        <div className="impostor-reveal">
          <p className="role-tag">{round.caught ? 'Caught' : 'Got away with it'}</p>
          <h2 className="final-title">
            {round.impostorName} was the impostor
          </h2>
          <p className="muted">
            {round.caught
              ? 'The room pinned it on them.'
              : 'The room could not agree, or pinned it on the wrong person.'}
          </p>
        </div>
        {celebrate && <Burst />}
      </div>

      <PromptCard round={round} />

      <section>
        <h2 className="section-title">Answers</h2>
        <ul className="answer-list">
          {(round.answers ?? []).map((a, i) => (
            <li
              key={a.playerId}
              className={[a.isYou ? 'you' : '', a.playerId === round.impostorId ? 'was-impostor' : '']
                .filter(Boolean)
                .join(' ')}
              style={{ '--i': i } as CSSProperties}
            >
              <span className="answer-name">
                {a.playerName}
                {a.playerId === round.impostorId && <span className="tag">impostor</span>}
              </span>
              <span className="answer-text">{a.skipped ? <em className="muted">was away</em> : a.text}</span>
            </li>
          ))}
        </ul>
      </section>

      <section>
        <h2 className="section-title">Votes</h2>
        <ul className="vote-list">
          {(round.votes ?? []).map((v) => (
            <li key={v.voterId}>
              <span className="answer-name">{v.voterName}</span>
              <span className="muted">
                {v.skipped ? (
                  'was away'
                ) : (
                  <>
                    pointed at <strong className={v.suspectId === round.impostorId ? 'right' : ''}>{v.suspectName}</strong>
                  </>
                )}
              </span>
            </li>
          ))}
        </ul>
      </section>

      <section>
        <h2 className="section-title">Points</h2>
        <ul className="guess-list">
          {(round.awards ?? []).map((a, i) => (
            <li key={a.playerId} className={a.isYou ? 'you' : ''} style={{ '--i': i } as CSSProperties}>
              <span className="guess-name">{a.playerName}</span>
              <span className="guess-detail muted">{a.reason}</span>
              <span className="guess-points">
                <Count value={a.points} prefix="+" />
              </span>
            </li>
          ))}
        </ul>
      </section>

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

function VoidedBody({ room, actions }: RoundPanelProps) {
  return (
    <div className="round-body centered">
      <h2>The impostor left</h2>
      <p className="muted">Nobody scores on a round the impostor walked out of.</p>
      {room.youAreHost ? (
        <button type="button" className="primary" onClick={actions.nextRound}>
          Next round
        </button>
      ) : (
        <p className="waiting muted">
          Waiting for the host to move on <Dots />
        </p>
      )}
    </div>
  )
}
