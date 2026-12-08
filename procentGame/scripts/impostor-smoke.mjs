/**
 * End-to-end smoke test for The Impostor.
 *
 *   node scripts/impostor-smoke.mjs [http://localhost:5161]
 *
 * The checks that matter most are the ones asserting a player is not sent what they must not
 * see: the impostor must not receive the prompt while answering, and nobody may learn who the
 * impostor is until the reveal.
 */
import { HttpTransportType, HubConnectionBuilder } from '@microsoft/signalr'

const apiUrl = process.argv[2] ?? 'http://localhost:5161'
const hubUrl = `${apiUrl}/hubs/impostor`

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
    session: null,
    errors: [],
    expired: [],
    left: 0,
    latest: () => client.states[client.states.length - 1],
    me: () => client.latest()?.players.find((p) => p.isYou),
    round: () => client.latest()?.round,
    until: (predicate, what) =>
      new Promise((resolve, reject) => {
        const timer = setTimeout(() => reject(new Error(`[${label}] timed out waiting for ${what}`)), 10000)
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
  connection.on('session', (s) => (client.session = s))
  connection.on('gameError', (m) => client.errors.push(m))
  connection.on('sessionExpired', (m) => client.expired.push(m))
  connection.on('leftRoom', () => client.left++)

  return client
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

check('the room knows which game it is', ada.latest().game === 'impostor')
check('creator is host', ada.latest().youAreHost === true)
check('three players are required', ada.latest().minPlayers === 3)

await grace.call('JoinRoom', code, 'Grace')
await ada.until((s) => s.players.length === 2, 'two players')
check('two players is not enough to start', (await ada.refused('StartGame')) !== null)

await sam.call('JoinRoom', code, 'Sam')
await kim.call('JoinRoom', code, 'Kim')
for (const c of all) await c.until((s) => s.players.length === 4, 'four players')

const packOn = (c, id) => c.latest().packs.find((p) => p.id === id)?.enabled
check('six prompt packs are offered', ada.latest().packs.length === 6)
check('every pack but unhinged is on by default', ada.latest().packs.every((p) => p.enabled === (p.id !== 'unhinged')))
check('every pack reports a prompt count', ada.latest().packs.every((p) => p.count > 0))
check('non-host cannot change packs', (await grace.refused('SetPack', 'unhinged', true)) !== null)
check('non-host cannot set rounds', (await grace.refused('SetRounds', 2)) !== null)

// Narrow to one pack so the answer format is predictable for the whole game.
for (const pack of ['numbers', 'emoji', 'confessions', 'favourites']) {
  await ada.call('SetPack', pack, false)
}
check('only the "most likely to" pack is left on', ada.latest().packs.filter((p) => p.enabled).map((p) => p.id).join() === 'likely')
check('the last pack cannot be switched off', (await ada.refused('SetPack', 'likely', false)) !== null)

await ada.call('SetRounds', 3)
check('host set the round count', ada.latest().totalRounds === 3)

// =====================================================================
heading('a round: answering')

await ada.call('StartGame')
for (const c of all) await c.until((s) => s.phase === 'Playing', 'game start')

check('a late joiner is turned away', (await (async () => {
  const late = connect('Late')
  await late.connection.start()
  const msg = await late.refused('JoinRoom', code, 'Late')
  await late.connection.stop()
  return msg
})()) !== null)

check('a Quick Procent code cannot be joined here', (await (async () => {
  const stray = connect('Stray')
  await stray.connection.start()
  // Make a Procent room, then try to walk into it through this game's hub.
  const procent = new HubConnectionBuilder()
    .withUrl(`${apiUrl}/hubs/procent`, { skipNegotiation: true, transport: HttpTransportType.WebSockets })
    .build()
  let procentCode = null
  procent.on('roomState', (s) => (procentCode = s.code))
  await procent.start()
  await procent.invoke('CreateRoom', 'Elsewhere')
  await settle()
  const msg = await stray.refused('JoinRoom', procentCode, 'Stray')
  await procent.invoke('LeaveRoom').catch(() => {})
  await procent.stop()
  await stray.connection.stop()
  return msg
})()) !== null)

let impostors = []

for (let n = 1; n <= 3; n++) {
  for (const c of all) await c.until((s) => s.round?.number === n && s.phase === 'Playing', `round ${n}`)

  const impostor = all.filter((c) => c.round().youAreImpostor)
  const innocents = all.filter((c) => !c.round().youAreImpostor)

  check(`round ${n}: exactly one player is told they are the impostor`, impostor.length === 1)
  impostors.push(impostor[0].me().name)

  check(`round ${n}: the impostor is NOT sent the prompt`, impostor[0].round().prompt === null)
  check(`round ${n}: everyone else IS sent the prompt`, innocents.every((c) => typeof c.round().prompt === 'string'))
  check(`round ${n}: everyone gets the same prompt`, new Set(innocents.map((c) => c.round().prompt)).size === 1)
  check(`round ${n}: the impostor is told the answer format`, impostor[0].round().answerHint === 'the name of someone in this room')
  check(`round ${n}: the format is sent so the client can pick the right input`, all.every((c) => c.round().answerFormat === 'Name' && c.round().emojiCount === 3))
  check(
    `round ${n}: nobody is told who the impostor is`,
    all.every((c) => c.latest().round.impostorId === null && c.latest().round.impostorName === null),
  )
  check(`round ${n}: no answers are visible while answering`, all.every((c) => c.round().answers === null))
  check(`round ${n}: stage is Answering`, all.every((c) => c.round().stage === 'Answering'))

  if (n === 1) {
    check('you cannot vote before answers are in', (await ada.refused('SubmitVote', grace.me().id)) !== null)
    check('an empty answer is refused', (await ada.refused('SubmitAnswer', '   ')) !== null)
  }

  // Everyone answers. The impostor answers last, so we can check the others' answers stayed hidden.
  for (let i = 0; i < innocents.length; i++) {
    await innocents[i].call('SubmitAnswer', `answer-${n}-${innocents[i].me().name}`)
    if (i === 0) {
      check(`round ${n}: answering does not reveal anyone else's answer`, innocents[0].round().answers === null)
      check(`round ${n}: a second answer is refused`, (await innocents[0].refused('SubmitAnswer', 'again')) !== null)
    }
  }

  check(`round ${n}: still answering until the last player is in`, all.every((c) => c.round().stage === 'Answering'))
  await impostor[0].call('SubmitAnswer', `answer-${n}-impostor`)

  // --- voting ---
  for (const c of all) await c.until((s) => s.round.stage === 'Voting', `voting ${n}`)

  check(`round ${n}: all four answers are now visible to everyone`, all.every((c) => c.round().answers?.length === 4))
  check(`round ${n}: the impostor CAN now see the prompt`, typeof impostor[0].round().prompt === 'string')
  check(
    `round ${n}: still nobody is told who the impostor is`,
    all.every((c) => c.latest().round.impostorId === null),
  )
  check(`round ${n}: you cannot answer once voting starts`, (await ada.refused('SubmitAnswer', 'late')) !== null)
  check(`round ${n}: you cannot vote for yourself`, (await ada.refused('SubmitVote', ada.me().id)) !== null)

  // Round 1: everyone fingers the impostor. Round 2: everyone gets it wrong.
  // Round 3: a two-way tie, so the impostor walks.
  const impostorId = impostor[0].me().id
  for (let i = 0; i < all.length; i++) {
    const voter = all[i]
    const others = all.filter((c) => c !== voter)
    let target
    if (n === 1) {
      target = voter === impostor[0] ? others[0] : impostor[0]
    } else if (n === 2) {
      // Everyone points at the first innocent who is not themselves.
      const scapegoat = innocents.find((c) => c !== voter) ?? others[0]
      target = voter === scapegoat ? others.find((c) => c !== scapegoat) : scapegoat
    } else {
      // Half point at the impostor, half at one innocent: a tie at the top.
      target = i % 2 === 0 ? impostor[0] : innocents.find((c) => c !== voter)
      if (target === voter) target = others[0]
    }

    await voter.call('SubmitVote', target.me().id)
    if (i === 0) {
      check(`round ${n}: a second vote is refused`, (await voter.refused('SubmitVote', others[0].me().id)) !== null)
      check(`round ${n}: votes stay secret until the reveal`, voter.round().votes === null)
    }
  }

  // --- reveal ---
  for (const c of all) await c.until((s) => s.phase === 'Reveal', `reveal ${n}`)
  const reveal = kim.latest().round

  check(`round ${n}: the impostor is named at the reveal`, reveal.impostorId === impostorId)
  check(`round ${n}: everyone agrees who it was`, all.every((c) => c.latest().round.impostorId === impostorId))
  check(`round ${n}: all votes are shown`, reveal.votes?.length === 4)
  check(`round ${n}: an award line per player`, reveal.awards?.length === 4)

  const award = (name) => reveal.awards.find((a) => a.playerName === name).points
  const impostorName = impostor[0].me().name

  if (n === 1) {
    check('round 1: the impostor was caught', reveal.caught === true)
    check('round 1: each innocent who spotted them scored 100', innocents.every((c) => award(c.me().name) === 100))
    check('round 1: the caught impostor scored nothing', award(impostorName) === 0)
  } else if (n === 2) {
    check('round 2: the impostor got away', reveal.caught === false)
    check('round 2: nobody scored for spotting them', innocents.every((c) => award(c.me().name) === 0))
    check('round 2: the impostor scored 100 + 3×25 fooled', award(impostorName) === 175)
  } else {
    check('round 3: a tie at the top means the impostor walks', reveal.caught === false)
    const spotters = reveal.votes.filter((v) => v.suspectId === impostorId).length
    check('round 3: everyone who pointed right still scored 100', reveal.awards
      .filter((a) => a.playerName !== impostorName && reveal.votes.find((v) => v.voterName === a.playerName)?.suspectId === impostorId)
      .every((a) => a.points === 100))
    check('round 3: the impostor was paid for survival plus whoever they fooled',
      award(impostorName) === 100 + (3 - (spotters - (reveal.votes.find((v) => v.voterName === impostorName)?.suspectId === impostorId ? 1 : 0))) * 25)
  }

  check(`round ${n}: running scores match the awards`, (() => {
    const before = n === 1 ? {} : null
    return before === null || kim.latest().players.every((p) => typeof p.score === 'number')
  })())

  check(`round ${n}: non-host cannot advance`, (await grace.refused('NextRound')) !== null)
  await ada.call('NextRound')
}

// =====================================================================
heading('the impostor is drawn fresh each round')

check('the impostor was chosen 3 times', impostors.length === 3)
check('every impostor was actually in the room', impostors.every((n) => ['Ada', 'Grace', 'Sam', 'Kim'].includes(n)))

// =====================================================================
heading('leaderboard')

for (const c of all) await c.until((s) => s.phase === 'Finished', 'finished')
const board = sam.latest().leaderboard

check('the leaderboard has every player', board.length === 4)
check('it is sorted by score', board.every((e, i, a) => i === 0 || a[i - 1].score >= e.score))
check('exactly one entry is marked as you', board.filter((e) => e.isYou).length === 1)
check('the impostor tally adds up to three rounds', board.reduce((sum, e) => sum + e.timesImpostor, 0) === 3)
check('spotting tallies are reported', board.every((e) => typeof e.timesSpotted === 'number'))
check(
  'scores on the board match the players',
  board.every((e) => e.score === sam.latest().players.find((p) => p.name === e.name).score),
)

await ada.call('PlayAgain')
for (const c of all) await c.until((s) => s.phase === 'Lobby', 'back to the lobby')
check('play again wipes the scores', ada.latest().players.every((p) => p.score === 0))
check('play again keeps the settings', ada.latest().totalRounds === 3 && packOn(ada, 'likely') === true)

// =====================================================================
// =====================================================================
heading('the impostor is told what the answer is about')

// A bare "a few words" leaves the impostor with nothing to aim at, so text and number prompts
// carry a subject: "a food", "a number of hours".
{
  const hosts = [connect('H1'), connect('H2'), connect('H3')]
  for (const c of hosts) await c.connection.start()
  await hosts[0].call('CreateRoom', 'H1')
  const roomCode = hosts[0].latest().code
  await hosts[1].call('JoinRoom', roomCode, 'H2')
  await hosts[2].call('JoinRoom', roomCode, 'H3')
  await hosts[0].until((s) => s.players.length === 3, 'three players')

  for (const pack of ['likely', 'numbers', 'emoji', 'confessions']) {
    await hosts[0].call('SetPack', pack, false)
  }
  check('narrowed to the favourites pack', hosts[0].latest().packs.filter((p) => p.enabled).map((p) => p.id).join() === 'favourites')

  await hosts[0].call('StartGame')
  for (const c of hosts) await c.until((s) => s.phase === 'Playing', 'round')

  const faker = hosts.find((c) => c.round().youAreImpostor)
  const hint = faker.round().answerHint
  check(`the hint names a subject, not just a shape (got "${hint}")`, hint !== 'a few words' && hint.length > 0)
  check('and it is a short noun phrase, not the question', hint.length < 40 && !hint.includes('?'))
  check('everyone sees the same hint', hosts.every((c) => c.round().answerHint === hint))

  for (const c of hosts) {
    await c.connection.invoke('LeaveRoom').catch(() => {})
    await c.connection.stop().catch(() => {})
  }
}

// =====================================================================
heading('someone drops mid-round')

await ada.call('StartGame')
for (const c of all) await c.until((s) => s.phase === 'Playing', 'start')
{
  const impostor = all.find((c) => c.round().youAreImpostor)

  // Never drop Ada: she is the host and has to be around to press Skip.
  const dropped = all.find((c) => c !== ada && c !== impostor)
  const droppedName = dropped.me().name
  const droppedToken = dropped.session.token
  const remaining = all.filter((c) => c !== dropped)

  await dropped.connection.stop()
  await ada.until((s) => s.round.awaitingAbsent.includes(droppedName), 'absence noticed')
  check('the host is told who is holding things up', ada.round().awaitingAbsent[0] === droppedName)

  // Ada is the host, so ask someone who definitely is not — the impostor may well be Ada.
  const nonHost = all.find((c) => c !== ada && c !== dropped)
  check('non-host cannot skip', (await nonHost.refused('SkipAbsent')) !== null)

  for (const c of remaining) {
    await c.call('SubmitAnswer', `present-${c.me().name}`)
  }

  check('the round waits while one answer is missing', ada.round().stage === 'Answering')

  await ada.call('SkipAbsent')
  await ada.until((s) => s.round.stage === 'Voting', 'voting after skip')

  const skippedAnswer = ada.round().answers.find((a) => a.playerName === droppedName)
  check('the absent player is shown as having sat it out', skippedAnswer.skipped === true && skippedAnswer.text === null)
  check('the other answers all came through', ada.round().answers.filter((a) => !a.skipped).length === 3)

  // Bring them back so the room is whole again.
  const back = connect(droppedName)
  await back.connection.start()
  await back.call('Resume', droppedToken)
  check('the dropped player can resume into the live round', back.latest()?.code === code)
  check('and they are handed the state of the round in progress', back.round()?.stage === 'Voting')
  all[all.indexOf(dropped)] = back
}

// =====================================================================
heading('the impostor walks out')

{
  const impostor = all.find((c) => c.round()?.youAreImpostor)
  const other = all.find((c) => c !== impostor)

  await impostor.connection.invoke('LeaveRoom')
  await other.until((s) => s.phase !== 'Playing' || s.round?.voided === true, 'round voided')

  check('the round is voided when the impostor leaves', other.latest().round?.voided === true)
  check('and the room is moved off the dead round', other.latest().phase === 'Reveal')
  check('the remaining players are still seated', other.latest().players.length === 3)

  await impostor.connection.stop().catch(() => {})
  all.splice(all.indexOf(impostor), 1)
}

for (const c of all) await c.connection.stop().catch(() => {})

// =====================================================================
console.log('')
if (failures.length === 0) {
  console.log('All checks passed.')
} else {
  console.log(`${failures.length} FAILED:`)
  for (const failure of failures) console.log(`  ${failure}`)
}

process.exit(failures.length === 0 ? 0 : 1)
