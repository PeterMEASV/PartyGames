/**
 * End-to-end smoke test for Prompter.
 *
 *   node scripts/prompter-smoke.mjs [http://localhost:5161]
 *
 * Run it against a server started with the fake generator, so it costs nothing and needs no keys:
 *
 *   Prompter__Generator=fake dotnet run --project ../server/API
 *
 * The fake writer fails on purpose when the first answer starts with "fail", and the fake
 * illustrator when the idea mentions "nopicture" — that is how this reaches the retry paths.
 *
 * The checks that matter most assert that a player is not sent what they must not see: nobody
 * else's answers or idea while creating, and no idea that has not gone up on screen yet.
 */
import { HttpTransportType, HubConnectionBuilder } from '@microsoft/signalr'

const apiUrl = process.argv[2] ?? 'http://localhost:5161'
const hubUrl = `${apiUrl}/hubs/prompter`

const failures = []
let section = ''

function check(label, condition) {
  console.log(`${condition ? 'PASS' : 'FAIL'}  ${label}`)
  if (!condition) failures.push(`${section}: ${label}`)
}

function heading(title) {
  section = title
  console.log(`\n--- ${title} ---`)
}

const settle = () => new Promise((r) => setTimeout(r, 250))

function connect(label) {
  const connection = new HubConnectionBuilder()
    .withUrl(hubUrl, { skipNegotiation: true, transport: HttpTransportType.WebSockets })
    .build()

  const client = {
    connection,
    label,
    states: [],
    errors: [],
    latest: () => client.states[client.states.length - 1],
    me: () => client.latest()?.players.find((p) => p.isYou),
    round: () => client.latest()?.round,
    /** Everything this player has been sent, as one string — for "must never contain" checks. */
    seen: () => JSON.stringify(client.states),
    until: (predicate, what) =>
      new Promise((resolve, reject) => {
        const timer = setTimeout(() => reject(new Error(`[${label}] timed out waiting for ${what}`)), 15000)
        const poll = setInterval(() => {
          const state = client.latest()
          if (state && predicate(state)) {
            clearTimeout(timer)
            clearInterval(poll)
            resolve(state)
          }
        }, 20)
      }),
    call: async (method, ...args) => {
      const before = client.states.length + client.errors.length
      await connection.invoke(method, ...args)
      await new Promise((resolve, reject) => {
        const timer = setTimeout(() => reject(new Error(`[${label}] no reply to ${method}`)), 10000)
        const poll = setInterval(() => {
          if (client.states.length + client.errors.length > before) {
            clearTimeout(timer)
            clearInterval(poll)
            resolve()
          }
        }, 20)
      })
    },
    refused: async (method, ...args) => {
      const before = client.errors.length
      await connection.invoke(method, ...args)
      await settle()
      return client.errors.length > before ? client.errors[client.errors.length - 1] : null
    },
  }

  connection.on('roomState', (s) => client.states.push(s))
  connection.on('gameError', (m) => client.errors.push(m))

  return client
}

const status = (c) => c.round()?.yourStatus

async function presentAll(players) {
  for (let i = 0; i < 10; i++) {
    const state = players[0].latest()
    if (state.round?.stage !== 'Presenting') return
    const presenterId = state.round.presenterIntro.playerId
    const presenter = players.find((c) => c.me().id === presenterId)
    if (!state.round.presenterIntro.shown) await presenter.call('ShowPresentation')
    await presenter.call('NextPresentation')
    await settle()
  }
}

// =====================================================================
heading('lobby')

const ada = connect('Ada')
const grace = connect('Grace')
const sam = connect('Sam')
const kim = connect('Kim')
const all = [ada, grace, sam, kim]
for (const c of all) await c.connection.start()

await ada.call('CreateRoom', 'Ada')
const code = ada.latest().code
console.log(`Room ${code}`)

check('the room knows which game it is', ada.latest().game === 'prompter')
check('three players are required', ada.latest().minPlayers === 3)
check('rounds default within the cap', ada.latest().totalRounds <= ada.latest().maxRounds)
check('rounds are capped at 10', ada.latest().maxRounds === 10)

await grace.call('JoinRoom', code, 'Grace')
check('two players is not enough to start', (await ada.refused('StartGame')) !== null)
await sam.call('JoinRoom', code, 'Sam')
await kim.call('JoinRoom', code, 'Kim')
for (const c of all) await c.until((s) => s.players.length === 4, 'four players')

check('more than 10 rounds is refused', (await ada.refused('SetRounds', 11)) !== null)
check('non-host cannot set rounds', (await grace.refused('SetRounds', 2)) !== null)
await ada.call('SetRounds', 3)
check('host can set rounds', ada.latest().totalRounds === 3)

await ada.call('StartGame')
for (const c of all) await c.until((s) => s.phase === 'Playing', 'the game to start')

// =====================================================================
heading('round 1: creating')

const round1 = ada.round()
check('everyone has the same theme', all.every((c) => c.round().theme === round1.theme))
check('the theme has three questions', round1.questions.length === 3)
check('everyone starts needing answers', all.every((c) => status(c) === 'NeedsAnswers'))

check(
  'six words is refused',
  (await ada.refused('SubmitAnswers', 'one two three four five six', 'b', 'c')) !== null,
)
check('a blank answer is refused', (await ada.refused('SubmitAnswers', 'zebra', '', 'c')) !== null)
check('six words joined by punctuation are refused', (await ada.refused('SubmitAnswers', 'one-two_three/four.five,six', 'b', 'c')) !== null)
check('six CamelCase words are refused', (await ada.refused('SubmitAnswers', 'OneTwoThreeFourFiveSix', 'b', 'c')) !== null)
check('one giant spaceless word is refused', (await ada.refused('SubmitAnswers', 'zebrasteakwithglitterfries', 'b', 'c')) !== null)

// Exactly five words, and a two-hump name that should count as one.
await ada.call('SubmitAnswers', 'zebra steak a la SpongeBob', 'glitter fries', 'black tie')
check('your own entry shows it generating', status(ada) === 'Generating' || status(ada) === 'Reviewing')
await ada.until((s) => s.round.yourStatus === 'Reviewing', 'Ada idea ready')

const adaEntry = ada.round().yourEntry
check('the idea has a title and description', !!adaEntry.title && !!adaEntry.description)
check('the idea has a picture', adaEntry.imageUrl !== null)
check('lock in and reroll are both offered', adaEntry.canLockIn && adaEntry.canReroll)

const image = await fetch(`${apiUrl}${adaEntry.imageUrl}`)
check('the picture is served', image.ok && (image.headers.get('content-type') ?? '').startsWith('image/'))
check('a made-up picture id is a 404', (await fetch(`${apiUrl}/api/prompter/images/${crypto.randomUUID()}`)).status === 404)

check('others are not sent your answers', ![grace, sam, kim].some((c) => c.seen().includes('zebra')))
check('others are not sent your entry', [grace, sam, kim].every((c) => c.round().yourEntry === null))
check('others are not sent your picture id', ![grace, sam, kim].some((c) => c.seen().includes(adaEntry.imageUrl)))

await ada.call('LockIn')
check('locked in', status(ada) === 'LockedIn')
check('the chip shows Ada done', grace.latest().players.find((p) => p.name === 'Ada').done === true)
check('cannot submit again once in', (await ada.refused('SubmitAnswers', 'a', 'b', 'c')) !== null)

// A writer failure: a free retry, and the answers can change.
await grace.call('SubmitAnswers', 'fail on purpose', 'pickled moon', 'very fancy')
await grace.until((s) => s.round.yourStatus === 'Failed', 'Grace failure')
check('a failed idea says why', !!grace.round().yourEntry.failure)
check('a failed idea can be retried', grace.round().yourEntry.canRetry)
check('a failed idea lets you change the answers', grace.round().yourEntry.canEditAnswers)
check('a failed idea cannot be locked in', (await grace.refused('LockIn')) !== null)

await grace.call('SubmitAnswers', 'penguin pie', 'pickled moon', 'very fancy')
await grace.until((s) => s.round.yourStatus === 'Reviewing', 'Grace idea ready')
check('changed answers were used', grace.round().yourEntry.answers[0] === 'penguin pie')
check('the failure did not spend the reroll', grace.round().yourEntry.canReroll)

// The reroll is all-in: it locks in on its own as soon as it lands.
const firstTitle = grace.round().yourEntry.title
await grace.call('Reroll')
await grace.until((s) => s.round.yourStatus === 'LockedIn', 'Grace reroll to lock in')
check('a reroll locks in by itself', status(grace) === 'LockedIn')
check('a second reroll is refused', (await grace.refused('Reroll')) !== null)

// A picture failure: the idea stands, the picture can be retried, and it can go in without one.
await sam.call('SubmitAnswers', 'nopicture soup', 'air', 'mild')
await sam.until((s) => s.round.yourStatus === 'Reviewing', 'Sam idea ready')
const samEntry = sam.round().yourEntry
check('an idea without a picture is still ready', samEntry.title !== null && samEntry.imageUrl === null)
check('the picture alone can be retried', samEntry.canRetry)
await sam.call('Retry')
await sam.until((s) => s.round.yourStatus === 'Reviewing' && s.round.yourEntry.status === 'Ready', 'Sam retry')
check('the retry kept the idea', sam.round().yourEntry.title === samEntry.title)
await sam.call('LockIn')
check('it can be locked in without a picture', status(sam) === 'LockedIn')

await kim.call('SubmitAnswers', 'giraffe', 'more giraffe', 'royal')
await kim.until((s) => s.round.yourStatus === 'Reviewing', 'Kim idea ready')
check('nobody else was sent Kim\'s idea', ![ada, grace, sam].some((c) => c.seen().includes(kim.round().yourEntry.title)))
await kim.call('LockIn')

for (const c of all) await c.until((s) => s.round.stage === 'Presenting', 'presenting')

// =====================================================================
heading('round 1: presenting')

const presenting = ada.round()
check('everyone presents', presenting.presenterCount === 4)
check('the first presenter is number 1', presenting.presenterNumber === 1)
check('the lineup is not sent while presenting', all.every((c) => c.round().ideas === null))

const presenterId = presenting.presenterIntro.playerId
const presenter = all.find((c) => c.me().id === presenterId)
check('the presenter is told it is them', status(presenter) === 'Presenting')

// The intro card: who is up, but not what they made.
const introTitle = presenter.states.flatMap((s) => (s.round?.yourEntry?.title ? [s.round.yourEntry.title] : [])).at(-1)
check('everyone sees who is up next', all.every((c) => c.round().presenterIntro?.playerId === presenterId))
check('the idea starts behind its intro card', all.every((c) => c.round().presenter === null && !c.round().presenterIntro.shown))
check(
  'nobody else is sent the idea before it is shown',
  all.filter((c) => c !== presenter).every((c) => !JSON.stringify(c.latest()).includes(introTitle)),
)
check('the presenter shows it before moving on', (await presenter.refused('NextPresentation')) !== null)

const bystander = all.find((c) => c !== presenter && c !== ada)
check('a bystander cannot show it', (await bystander.refused('ShowPresentation')) !== null)
await presenter.call('ShowPresentation')
await settle()
check('showing puts it up for everyone', all.every((c) => c.round().presenter?.title === introTitle))
check('a bystander cannot move the presenter on', (await bystander.refused('NextPresentation')) !== null)

// Of the ideas not yet up, none may reach anyone else.
const unseen = [ada, grace, sam, kim]
  .filter((c) => c !== presenter)
  .map((c) => c.states.flatMap((s) => (s.round?.yourEntry?.title ? [s.round.yourEntry.title] : [])).at(-1))
  .filter(Boolean)
check(
  'ideas not yet shown are not sent to others',
  unseen.every((title) => all.filter((c) => c.round().yourEntry?.title !== title).every((c) => !JSON.stringify(c.latest()).includes(title))),
)
check('the rerolled idea replaced the first one', !all.some((c) => JSON.stringify(c.latest()).includes(firstTitle)))

await presentAll(all)
for (const c of all) await c.until((s) => s.round.stage === 'Voting', 'voting')

// =====================================================================
heading('round 1: voting')

check('every idea is in the vote', ada.round().ideas.length === 4)
const id = (c) => c.me().id
check('voting for yourself is refused', (await ada.refused('SubmitVote', id(ada))) !== null)

// A two-way tie at the top: both get their votes, neither gets the bonus.
await ada.call('SubmitVote', id(grace))
await sam.call('SubmitVote', id(grace))
await kim.call('SubmitVote', id(ada))
check('a second vote is refused', (await ada.refused('SubmitVote', id(kim))) !== null)
await grace.call('SubmitVote', id(ada))

for (const c of all) await c.until((s) => s.phase === 'Reveal', 'the reveal')

// =====================================================================
heading('round 1: reveal')

check('a tie has no winner', ada.round().winnerName === null)
check('Ada scores a point a vote, no bonus', ada.me().score === 2)
check('Grace scores a point a vote, no bonus', grace.me().score === 2)
check('results list everyone who presented', ada.round().results.length === 4)
check('non-host cannot start the next round', (await grace.refused('NextRound')) !== null)

await ada.call('NextRound')
for (const c of all) await c.until((s) => s.phase === 'Playing' && s.currentRound === 2, 'round 2')

// =====================================================================
heading('round 2: an outright winner, and the host skipping')

check('a new theme', ada.round().theme !== round1.theme)
for (const [c, word] of [[ada, 'otter'], [grace, 'llama'], [sam, 'heron'], [kim, 'yak']]) {
  await c.call('SubmitAnswers', word, 'cake', 'posh')
}
for (const c of all) {
  await c.until((s) => s.round.yourStatus === 'Reviewing', `${c.label} ready`)
  await c.call('LockIn')
}
for (const c of all) await c.until((s) => s.round.stage === 'Presenting', 'presenting')

// The host skips whoever is on, unless that is the host.
const onNow = ada.round().presenterIntro.playerId
if (onNow !== id(ada)) {
  await ada.call('HostSkip')
  check('the host can skip a presenter, even before they show it', ada.round().presenterIntro?.playerId !== onNow)
}
await presentAll(all)
for (const c of all) await c.until((s) => s.round.stage === 'Voting', 'voting')

await ada.call('SubmitVote', id(kim))
await grace.call('SubmitVote', id(kim))
await sam.call('SubmitVote', id(kim))
check('voting waits for Kim', ada.latest().phase === 'Playing')
await ada.call('HostSkip')
for (const c of all) await c.until((s) => s.phase === 'Reveal', 'the reveal')

check('Kim wins outright', ada.round().winnerName === 'Kim')
check('Kim gets 3 votes plus the bonus', ada.round().results.find((r) => r.playerName === 'Kim').points === 4)
check('the closed vote counts for nobody', ada.round().votesIn === 4)

await ada.call('NextRound')
for (const c of all) await c.until((s) => s.currentRound === 3, 'round 3')

// =====================================================================
heading('round 3: the host starts presenting early')

await ada.call('SubmitAnswers', 'snail', 'sauce', 'humble')
await ada.until((s) => s.round.yourStatus === 'Reviewing', 'Ada ready')
check('non-host cannot skip', (await grace.refused('HostSkip')) !== null)
await ada.call('HostSkip')
for (const c of all) await c.until((s) => s.round.stage !== 'Creating' || s.phase !== 'Playing', 'creating to end')

check('only the finished idea goes up', ada.round().presenterCount === 1)
await presentAll(all)
for (const c of all) await c.until((s) => s.round.stage === 'Voting' || s.phase === 'Reveal', 'voting')
check('the only presenter has nothing to vote for', status(ada) === 'NothingToVoteFor')
await grace.call('SubmitVote', id(ada))
await sam.call('SubmitVote', id(ada))
await kim.call('SubmitVote', id(ada))
for (const c of all) await c.until((s) => s.phase === 'Reveal', 'the reveal')
check('Ada wins it', ada.round().winnerName === 'Ada')

await ada.call('NextRound')
for (const c of all) await c.until((s) => s.phase === 'Finished', 'the end')

// =====================================================================
heading('finished')

const board = ada.latest().leaderboard
check('everyone is on the leaderboard', board.length === 4)
check('the leaderboard is sorted', board.every((e, i) => i === 0 || board[i - 1].score >= e.score))
check('the leaderboard counts rounds won', board.find((e) => e.name === 'Kim').roundsWon === 1)

const gallery = ada.latest().gallery
check('the gallery has every round', gallery?.length === 3 && gallery.every((g) => g.mode === 'Ffa' && g.tournament === null))
check('the gallery has every idea that went up', gallery[0].ideas.length === 4 && gallery[2].ideas.length === 1)
check('gallery ideas keep their answers', gallery[0].ideas.every((i) => i.answers.length === 3 && i.title))
const ffaPicture = gallery.flatMap((g) => g.ideas).find((i) => i.imageUrl)?.imageUrl
const ffaFetched = ffaPicture ? await fetch(`${apiUrl}${ffaPicture}`) : null
check('a picture from the gallery loads', ffaFetched?.ok === true)

await ada.call('PlayAgain')
for (const c of all) await c.until((s) => s.phase === 'Lobby', 'the lobby')
check('scores reset', ada.latest().players.every((p) => p.score === 0))

for (const c of all) await c.connection.stop()

// =====================================================================
heading('someone leaves: their idea stays on record')

const quad = ['Ann', 'Ben', 'Cat', 'Dev'].map(connect)
for (const c of quad) await c.connection.start()
const [ann, ben, cat, dev] = quad
await ann.call('CreateRoom', 'Ann')
for (const c of [ben, cat, dev]) await c.call('JoinRoom', ann.latest().code, c.label)
await ann.call('SetRounds', 1)
await ann.call('StartGame')
await settle()

for (const c of quad) await c.call('SubmitAnswers', `${c.label} soup`, 'toast', 'fancy')
for (const c of quad) await c.until((s) => s.round?.yourStatus === 'Reviewing', 'a ready idea')
for (const c of quad) await c.call('LockIn')
await ann.until((s) => s.round?.stage === 'Presenting', 'presenting')
const devsTitle = dev.round().yourEntry?.title ?? dev.states.flatMap((s) => (s.round?.yourEntry?.title ? [s.round.yourEntry.title] : [])).at(-1)

await dev.connection.invoke('LeaveRoom')
await dev.connection.stop()
const stayed = [ann, ben, cat]
await settle()
check('the game carries on with three', ann.latest().phase === 'Playing')
check('their idea is out of the running', ann.round().presenterCount === 3)

await presentAll(stayed)
await ann.until((s) => s.round?.stage === 'Voting', 'voting')
check('their idea cannot be voted for', !ann.round().ideas.some((i) => i.title === devsTitle))
await ann.call('SubmitVote', id(ben))
await ben.call('SubmitVote', id(cat))
await cat.call('SubmitVote', id(ann))
await ann.until((s) => s.phase === 'Reveal', 'the reveal')
check('their idea is not in the results', !ann.round().results.some((r) => r.title === devsTitle))

await ann.call('NextRound')
await ann.until((s) => s.phase === 'Finished', 'the end')
const kept = ann.latest().gallery[0].ideas.find((i) => i.title === devsTitle)
check('their idea is in the gallery', !!kept)
check('credited to them by name', kept?.playerName === 'Dev')
check('with its picture', !!kept?.imageUrl && (await fetch(`${apiUrl}${kept.imageUrl}`)).ok)
check('they are not on the leaderboard', !ann.latest().leaderboard.some((e) => e.name === 'Dev'))

for (const c of stayed) await c.connection.stop()

console.log(failures.length === 0 ? '\nALL PASSED' : `\n${failures.length} FAILED:\n  ${failures.join('\n  ')}`)
process.exit(failures.length === 0 ? 0 : 1)
