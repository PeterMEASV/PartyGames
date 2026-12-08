/**
 * End-to-end smoke test against a running API and its database.
 *
 *   node scripts/smoke.mjs [http://localhost:5161]
 *
 * Plays a complete free-for-all game with three players and a complete teams game with four,
 * checking the rules that matter: who sees the secret, who sees which clue, the scoring curve,
 * host-only controls, rotation, skipping an absent player, and the final leaderboard.
 */
import { HubConnectionBuilder } from '@microsoft/signalr'

const apiUrl = process.argv[2] ?? 'http://localhost:5161'
const hubUrl = `${apiUrl}/hubs/procent`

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

function connect(label) {
  const connection = new HubConnectionBuilder().withUrl(hubUrl).build()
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
    /** Waits for a state that satisfies the predicate. */
    until: (predicate, what) =>
      new Promise((resolve, reject) => {
        const timer = setTimeout(
          () => reject(new Error(`[${label}] timed out waiting for ${what}`)),
          10000,
        )
        const poll = setInterval(() => {
          const state = client.latest()
          if (state && predicate(state)) {
            clearTimeout(timer)
            clearInterval(poll)
            resolve(state)
          }
        }, 20)
      }),
    /** Invokes and waits until the server has answered (a state or an error). */
    call: async (method, ...args) => {
      const before = client.states.length + client.errors.length
      await client.connection.invoke(method, ...args)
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
    /** Invokes expecting the server to say no, and returns the message. */
    refused: async (method, ...args) => {
      const before = client.errors.length
      await client.connection.invoke(method, ...args)
      await settle()
      return client.errors.length > before ? client.errors[client.errors.length - 1] : null
    },
  }

  connection.on('roomState', (state) => client.states.push(state))
  connection.on('session', (session) => (client.session = session))
  connection.on('gameError', (message) => client.errors.push(message))
  connection.on('sessionExpired', (message) => client.expired.push(message))
  connection.on('leftRoom', () => client.left++)

  return client
}

const settle = () => new Promise((r) => setTimeout(r, 250))

/** A guess a known distance from the answer, kept inside 0-100. */
const offBy = (actual, distance) => (actual + distance <= 100 ? actual + distance : actual - distance)

/** Mirrors Scoring.Points: 100 × (1 − d/50)² with a (50 − d) floor, zero at 50 and beyond. */
const curve = (d) => (d >= 50 ? 0 : Math.max(Math.round(100 * (1 - d / 50) ** 2), 50 - d))

const giverOf = (state) => state.players.find((p) => p.role === 'ClueGiver')

// =====================================================================
heading('scoring curve (pure)')
check('dead on is 100', curve(0) === 100)
check('5 off is 81', curve(5) === 81)
check('10 off is 64', curve(10) === 64)
check('every single point closer is worth strictly more', [...Array(50).keys()].every((d) => curve(d) > curve(d + 1)))
check('20 off is 36 (quadratic still wins)', curve(20) === 36)
check('30 off is 20 (linear floor takes over)', curve(30) === 20)
check('49 off is 1', curve(49) === 1)
check('50 off is 0', curve(50) === 0)

// =====================================================================
heading('free-for-all: lobby')

const ada = connect('Ada')
const grace = connect('Grace')
const sam = connect('Sam')
const extra = connect('Extra')
for (const c of [ada, grace, sam, extra]) await c.connection.start()

await ada.call('CreateRoom', 'Ada')
const code = ada.latest().code
console.log(`Room ${code}`)
check('creator is host', ada.latest().youAreHost === true)
check('room opens in the lobby', ada.latest().phase === 'Lobby')
check('the room state names its game', ada.latest().game === 'procent')

// The shell's two HTTP questions: what can I play, and which game is this code for?
const catalogue = await (await fetch(`${apiUrl}/api/games`)).json()
check('the catalogue lists Quick Procent as available', catalogue.some((g) => g.id === 'procent' && g.available === true && g.maxPlayers === 12))
const summary = await (await fetch(`${apiUrl}/api/rooms/${code}`)).json()
check('a code can be looked up without joining', summary.game === 'procent' && summary.code === code && summary.players === 1 && summary.phase === 'Lobby')
check('an unknown code is a 404', (await fetch(`${apiUrl}/api/rooms/ZZZZ`)).status === 404)

await grace.call('JoinRoom', code, 'Grace')
await sam.call('JoinRoom', code, 'Sam')
await extra.call('JoinRoom', code, 'Sam')
await ada.until((s) => s.players.length === 4, 'four players')
check('a duplicate name is made unique', extra.me().name === 'Sam (2)')
check('joiners are not host', grace.latest().youAreHost === false)

check('non-host cannot change rounds', (await grace.refused('SetRounds', 3)) !== null)
check('non-host cannot kick', (await grace.refused('KickPlayer', extra.me().id)) !== null)

await ada.call('KickPlayer', extra.me().id)
await ada.until((s) => s.players.length === 3, 'kick applied')
await settle()
check('kicked player is told they left', extra.left === 1)
check('kicked player token no longer resumes', await (async () => {
  const again = connect('Extra again')
  await again.connection.start()
  await again.connection.invoke('Resume', extra.session.token)
  await settle()
  const ok = again.expired.length === 1
  await again.connection.stop()
  return ok
})())

await ada.call('SetRounds', 4)
check('host set the round count', ada.latest().totalRounds === 4)
check('out-of-range rounds refused', (await ada.refused('SetRounds', 0)) !== null)
check('mode defaults to free-for-all', ada.latest().mode === 'FreeForAll')

const packOn = (c, id) => c.latest().packs.find((p) => p.id === id)?.enabled
check('nine packs are offered', ada.latest().packs.length === 9)
check('every pack but unhinged is on by default', ada.latest().packs.every((p) => p.enabled === (p.id !== 'unhinged')))
check('every pack reports a question count', ada.latest().packs.every((p) => p.count > 0))
check('non-host cannot change packs', (await grace.refused('SetPack', 'unhinged', true)) !== null)
check('an unknown pack is refused', (await ada.refused('SetPack', 'nonsense', true)) !== null)
await ada.call('SetPack', 'unhinged', true)
check('host switched unhinged on, and everyone sees it', packOn(ada, 'unhinged') === true && packOn(grace, 'unhinged') === true)
await ada.call('SetPack', 'unhinged', false)
check('host switched unhinged off again', packOn(ada, 'unhinged') === false)

// Narrow the draw to one pack so every round's theme can be checked against it.
for (const pack of ['games', 'food', 'animals', 'people', 'places', 'objects', 'activities']) {
  await ada.call('SetPack', pack, false)
}
check('only the words pack is left on', ada.latest().packs.filter((p) => p.enabled).map((p) => p.id).join() === 'words')
check('the last pack cannot be switched off', (await ada.refused('SetPack', 'words', false)) !== null)
check('catch-up rules are published', ada.latest().catchUpGap === 100 && ada.latest().catchUpMultiplier === 1.5)

// =====================================================================
heading('free-for-all: four rounds, with a catch-up boost')

const ffa = [ada, grace, sam]
const ffaPoints = { Ada: 0, Grace: 0, Sam: 0 }
const expectedGiverOrder = ['Ada', 'Grace', 'Sam', 'Ada']

// Distances for [first, second] guesser each round (guessers keep the ffa order minus the giver).
// R1 Ada gives:   Grace 0 → 100, Sam 50 → 0, Ada +50        → Ada 50,  Grace 100, Sam 0
// R2 Grace gives: Ada 0 → 100,   Sam 50 → 0, Grace +50      → Ada 150, Grace 150, Sam 0
//   Sam is now ≥100 behind BOTH others → boosted from round 3.
// R3 Sam gives:   Ada 50 → 0, Grace 50 → 0; Sam +0 (×1.5 of 0)  → unchanged
// R4 Ada gives:   Grace 0 → 100, Sam 0 → 100 ×1.5 = 150; Ada +125 → Ada 275, Grace 250, Sam 150
const plan = [
  { distances: [0, 50], giverEarns: 50 },
  { distances: [0, 50], giverEarns: 50 },
  { distances: [50, 50], giverEarns: 0 },
  { distances: [0, 0], giverEarns: 125 },
]
const boostedFrom = 3

await ada.call('StartGame')
for (const c of ffa) await c.until((s) => s.phase === 'Playing', 'game start')

check('a late joiner is turned away', (await (async () => {
  const late = connect('Late')
  await late.connection.start()
  const msg = await late.refused('JoinRoom', code, 'Late')
  await late.connection.stop()
  return msg
})()) !== null)

for (let n = 1; n <= 4; n++) {
  for (const c of ffa) await c.until((s) => s.round?.number === n && s.phase === 'Playing', `round ${n}`)

  const state = ada.latest()
  const giverName = giverOf(state).name
  const giver = ffa.find((c) => c.me().name === giverName)
  const guessers = ffa.filter((c) => c !== giver)
  const { distances, giverEarns } = plan[n - 1]

  check(`round ${n}: clue giver is ${expectedGiverOrder[n - 1]} (rotation by seat)`, giverName === expectedGiverOrder[n - 1])
  check(`round ${n}: exactly one clue giver`, state.players.filter((p) => p.role === 'ClueGiver').length === 1)
  check(`round ${n}: giver sees the secret`, typeof giver.latest().round.secretValue === 'number')
  check(`round ${n}: guessers do not see the secret`, guessers.every((c) => c.latest().round.secretValue === null))
  check(`round ${n}: theme comes from the only enabled pack`, ffa.every((c) => c.latest().round.theme.pack === 'words' && c.latest().round.theme.packName === 'Words & nonsense'))
  check(`round ${n}: guessers are waiting for the clue`, guessers.every((c) => c.latest().round.yourStatus === 'WaitingForClue'))
  check(`round ${n}: giver's status is NeedsClue`, giver.latest().round.yourStatus === 'NeedsClue')

  // The boost is fixed at round start from the standings at that moment.
  const samBoosted = state.players.find((p) => p.name === 'Sam').boosted
  check(`round ${n}: Sam ${n >= boostedFrom ? 'is' : 'is not yet'} boosted`, samBoosted === n >= boostedFrom)
  check(`round ${n}: nobody else is boosted`, state.players.filter((p) => p.name !== 'Sam').every((p) => p.boosted === false))

  if (n === 1) {
    check('a guesser cannot submit the clue', (await guessers[0].refused('SubmitClue', 'nope')) !== null)
    check('a guesser cannot guess before the clue', (await guessers[0].refused('SubmitGuess', 50)) !== null)
  }

  const secret = giver.latest().round.secretValue
  await giver.call('SubmitClue', `clue ${n}`)
  for (const c of guessers) await c.until((s) => s.round.yourStatus === 'NeedsGuess', 'clue arrives')
  check(`round ${n}: guessers received the clue`, guessers.every((c) => c.latest().round.clue === `clue ${n}`))
  check(`round ${n}: giver cannot guess`, (await giver.refused('SubmitGuess', secret)) !== null)

  for (let i = 0; i < guessers.length; i++) {
    await guessers[i].call('SubmitGuess', offBy(secret, distances[i]))
    if (i === 0) {
      check(`round ${n}: first guesser is now waiting for others`, guessers[0].latest().round.yourStatus === 'WaitingForOthers')
      check(`round ${n}: guess counter advanced`, guessers[0].latest().round.guessesIn === 1 && guessers[0].latest().round.guessesExpected === 2)
      check(`round ${n}: a second guess is refused`, (await guessers[0].refused('SubmitGuess', 1)) !== null)
    }
  }

  for (const c of ffa) await c.until((s) => s.phase === 'Reveal', `reveal ${n}`)
  const reveal = grace.latest()
  const [group] = reveal.round.results
  const byName = Object.fromEntries(group.guesses.map((g) => [g.playerName, g]))

  check(`round ${n}: everyone sees the secret at reveal`, ffa.every((c) => c.latest().round.secretValue === secret))
  check(`round ${n}: one result group in free-for-all`, reveal.round.results.length === 1 && group.teamId === null)

  // Each guesser's points: the curve, times 1.5 if they were boosted this round.
  for (let i = 0; i < guessers.length; i++) {
    const name = guessers[i].me().name
    const boosted = name === 'Sam' && n >= boostedFrom
    const expected = boosted ? Math.round(curve(distances[i]) * 1.5) : curve(distances[i])
    check(`round ${n}: ${name} ${distances[i]} off scored ${expected}${boosted ? ' (boosted)' : ''}`, byName[name].points === expected && byName[name].boosted === boosted)
    ffaPoints[name] += expected
  }
  check(`round ${n}: giver earned ${giverEarns}${giverName === 'Sam' && n >= boostedFrom ? ' (boosted)' : ''}`, group.clueGiverPoints === giverEarns && group.clueGiverBoosted === (giverName === 'Sam' && n >= boostedFrom))
  ffaPoints[giverName] += giverEarns

  check(`round ${n}: verdicts attached`, group.guesses.every((g) => typeof g.verdict === 'string'))
  check(`round ${n}: running scores are right`, reveal.players.every((p) => p.score === ffaPoints[p.name]))

  check(`round ${n}: non-host cannot advance`, (await grace.refused('NextRound')) !== null)
  await ada.call('NextRound')
}

for (const c of ffa) await c.until((s) => s.phase === 'Finished', 'finished')
const final = sam.latest()
check('leaderboard is present', Array.isArray(final.leaderboard) && final.leaderboard.length === 3)
check('leaderboard is sorted by score', final.leaderboard.every((e, i, a) => i === 0 || a[i - 1].score >= e.score))
// See the plan above: Ada 50+100+0+125, Grace 100+50+0+100, Sam 0+0+0+150 (the boosted dead-on).
check('final scores are 275 / 250 / 150', final.leaderboard.map((e) => `${e.name}:${e.score}`).join(' ') === 'Ada:275 Grace:250 Sam:150')
check('ranks are 1, 2, 3', final.leaderboard.map((e) => e.rank).join(',') === '1,2,3')
check('every player has a best guess', final.leaderboard.every((e) => e.bestGuess !== null))
check("Ada's and Grace's best is a dead-on 100", final.leaderboard.filter((e) => e.name !== 'Sam').every((e) => e.bestGuess.points === 100 && e.bestGuess.guess === e.bestGuess.actual))
check("Sam's best is the boosted dead-on 150", final.leaderboard.find((e) => e.name === 'Sam').bestGuess.points === 150)
check('best guess names its clue', final.leaderboard.every((e) => /^clue \d$/.test(e.bestGuess.clue)))
check('exactly one entry is marked as you', final.leaderboard.filter((e) => e.isYou).length === 1)

await ada.call('PlayAgain')
for (const c of ffa) await c.until((s) => s.phase === 'Lobby', 'back to lobby')
check('play again wipes scores', ada.latest().players.every((p) => p.score === 0))
check('play again keeps the settings', ada.latest().totalRounds === 4 && ada.latest().packs.filter((p) => p.enabled).map((p) => p.id).join() === 'words')

// =====================================================================
heading('free-for-all: skipping an absent player')

await ada.call('SetRounds', 1)
await ada.call('StartGame')
for (const c of ffa) await c.until((s) => s.phase === 'Playing', 'start')
{
  const state = ada.latest()
  const giver = ffa.find((c) => c.me().name === giverOf(state).name)
  const guessers = ffa.filter((c) => c !== giver)
  await giver.call('SubmitClue', 'going going')
  for (const c of guessers) await c.until((s) => s.round.yourStatus === 'NeedsGuess', 'clue')

  await guessers[0].call('SubmitGuess', 50)
  const dropped = guessers[1]
  const droppedToken = dropped.session.token
  const droppedName = dropped.me().name
  await dropped.connection.stop()
  await giver.until((s) => s.round.awaitingAbsent.includes(droppedName), 'absence noticed')

  check('the host is told who is holding things up', giver.latest().round.awaitingAbsent[0] === droppedName)
  check('non-host cannot skip', (await guessers[0].refused('SkipAbsent')) !== null)

  await ada.call('SkipAbsent')
  await giver.until((s) => s.phase === 'Reveal', 'reveal after skip')
  const [group] = giver.latest().round.results
  const skipped = group.guesses.find((g) => g.playerName === droppedName)
  check('absent player is recorded as skipped with 0', skipped && skipped.guess === null && skipped.points === 0)
  check('the giver only averages real guesses', group.clueGiverPoints === group.guesses.find((g) => g.playerName !== droppedName).points)

  // Bring them back so the room is whole for cleanup.
  const back = connect(droppedName)
  await back.connection.start()
  await back.call('Resume', droppedToken)
  check('the skipped player can still come back', back.latest()?.code === code)
  ffa[ffa.indexOf(dropped)] = back
  await ada.call('NextRound')
  await ada.until((s) => s.phase === 'Finished', 'finished')
  await ada.call('PlayAgain')
}

for (const c of ffa) await c.connection.stop()

// =====================================================================
heading('teams: lobby')

const t = { ada: connect('Ada'), grace: connect('Grace'), sam: connect('Sam'), kim: connect('Kim') }
const all = Object.values(t)
for (const c of all) await c.connection.start()

await t.ada.call('CreateRoom', 'Ada')
const tcode = t.ada.latest().code
console.log(`Room ${tcode}`)
await t.grace.call('JoinRoom', tcode, 'Grace')
await t.sam.call('JoinRoom', tcode, 'Sam')

check('teams cannot start with three', (await (async () => {
  await t.ada.call('SetMode', 'Teams')
  return t.ada.refused('StartGame')
})()) !== null)

await t.kim.call('JoinRoom', tcode, 'Kim')
for (const c of all) await c.until((s) => s.players.length === 4 && s.teams.length === 2, 'two teams')

const teamOf = (c) => c.latest().teams.find((tm) => tm.id === c.me().teamId)
check('four players form two teams of two', t.ada.latest().teams.every((tm) => tm.memberIds.length === 2))
check('Ada and Grace are paired by seat', teamOf(t.ada).ordinal === 1 && teamOf(t.grace).ordinal === 1)
check('Sam and Kim are paired by seat', teamOf(t.sam).ordinal === 2 && teamOf(t.kim).ordinal === 2)
check('joining a full team is refused', (await t.sam.refused('ChooseTeam', 1)) !== null)
check('non-host cannot shuffle', (await t.sam.refused('ShuffleTeams')) !== null)

await t.ada.call('ShuffleTeams')
for (const c of all) await c.until((s) => s.teams.every((tm) => tm.memberIds.length === 2), 'shuffled')
check('shuffle keeps two full teams', t.ada.latest().teams.length === 2)

// Move to a definite arrangement: Grace swaps with whoever is on Sam's team, if needed.
{
  const s = t.ada.latest()
  const graceTeam = s.teams.find((tm) => tm.memberIds.includes(t.grace.me().id))
  const samTeam = s.teams.find((tm) => tm.memberIds.includes(t.sam.me().id))
  if (graceTeam.id === samTeam.id) {
    // Grace and Sam together; move Kim... simply rotate Grace out to the other team via a temp swap.
    const other = s.teams.find((tm) => tm.id !== graceTeam.id)
    const otherMember = all.find((c) => other.memberIds.includes(c.me().id))
    // Free a slot: otherMember can't leave to a full team, so use a third team? Not needed —
    // ChooseTeam requires a free slot, so just verify the refusal and accept the arrangement.
    check('a player cannot move into a full team after shuffle', (await otherMember.refused('ChooseTeam', graceTeam.ordinal)) !== null)
  }
}

await t.ada.call('SetRounds', 2)

// Teams plays with the unhinged pack switched on, so that draw path is exercised end to end.
// Which themes come up is random, so nothing here asserts an adult one appeared.
await t.ada.call('SetPack', 'unhinged', true)
check('unhinged pack switched on for the teams game', t.kim.latest().packs.find((p) => p.id === 'unhinged').enabled === true)
check('no team is boosted at the start', t.kim.latest().teams.every((tm) => tm.boosted === false))

// =====================================================================
heading('teams: two rounds')

await t.ada.call('StartGame')
for (const c of all) await c.until((s) => s.phase === 'Playing', 'start')

let previousGivers = null
for (let n = 1; n <= 2; n++) {
  for (const c of all) await c.until((s) => s.round?.number === n && s.phase === 'Playing', `round ${n}`)

  const state = t.ada.latest()
  const givers = all.filter((c) => c.me().role === 'ClueGiver')
  const guessers = all.filter((c) => c.me().role === 'Guesser')

  check(`round ${n}: two clue givers, one per team`, givers.length === 2 && new Set(givers.map((c) => c.me().teamId)).size === 2)
  check(`round ${n}: two guessers`, guessers.length === 2)
  check(`round ${n}: same secret for both givers`, givers[0].latest().round.secretValue === givers[1].latest().round.secretValue)
  check(`round ${n}: same theme for everyone`, all.every((c) => c.latest().round.theme.question === state.round.theme.question))
  check(`round ${n}: guessers do not see the secret`, guessers.every((c) => c.latest().round.secretValue === null))
  if (previousGivers) {
    check(`round ${n}: givers alternate within each team`, givers.every((c) => !previousGivers.includes(c.me().id)))
  }
  previousGivers = givers.map((c) => c.me().id)

  const secret = givers[0].latest().round.secretValue
  const teammateOf = (giver) => guessers.find((c) => c.me().teamId === giver.me().teamId)

  // Team 1 always nails it and Team 2 is always 20 off, so the totals are predictable.
  const giverA = givers.find((c) => teamOf(c).ordinal === 1)
  const giverB = givers.find((c) => teamOf(c).ordinal === 2)

  // Only Team 1's giver submits first, then check Team 2's guesser still sees nothing.
  await giverA.call('SubmitClue', `team clue A${n}`)
  await teammateOf(giverA).until((s) => s.round.clue === `team clue A${n}`, 'own clue')
  const otherGuesser = teammateOf(giverB)
  check(`round ${n}: a clue is only visible inside its team`, otherGuesser.latest().round.clue === null && otherGuesser.latest().round.yourStatus === 'WaitingForClue')
  check(`round ${n}: the other guesser cannot guess on a clue they do not have`, (await otherGuesser.refused('SubmitGuess', 50)) !== null)

  await giverB.call('SubmitClue', `team clue B${n}`)
  await otherGuesser.until((s) => s.round.clue === `team clue B${n}`, 'other clue')
  check(`round ${n}: each guesser sees exactly their own team's clue`, teammateOf(giverA).latest().round.clue === `team clue A${n}` && otherGuesser.latest().round.clue === `team clue B${n}`)

  await teammateOf(giverA).call('SubmitGuess', offBy(secret, 0))
  await otherGuesser.call('SubmitGuess', offBy(secret, 20))

  for (const c of all) await c.until((s) => s.phase === 'Reveal', `reveal ${n}`)
  const reveal = t.kim.latest()
  check(`round ${n}: two result groups at reveal`, reveal.round.results.length === 2)
  check(`round ${n}: both clues are visible after the reveal`, reveal.round.results.map((g) => g.clue).sort().join('|') === `team clue A${n}|team clue B${n}`)
  const winning = reveal.round.results.find((g) => g.clue === `team clue A${n}`)
  const losing = reveal.round.results.find((g) => g.clue === `team clue B${n}`)
  check(`round ${n}: Team 1's guess scored 100`, winning.teamName === 'Team 1' && winning.guesses[0].points === 100)
  check(`round ${n}: Team 2's guess scored 36`, losing.teamName === 'Team 2' && losing.guesses[0].points === 36)
  const team1 = reveal.teams.find((tm) => tm.ordinal === 1)
  const team2 = reveal.teams.find((tm) => tm.ordinal === 2)
  check(`round ${n}: team scores accumulate (${100 * n} / ${36 * n})`, team1.score === 100 * n && team2.score === 36 * n)

  await t.ada.call('NextRound')
}

for (const c of all) await c.until((s) => s.phase === 'Finished', 'finished')
const tfinal = t.grace.latest()
check('teams leaderboard has two entries', tfinal.leaderboard.length === 2)
check('entries name both members', tfinal.leaderboard.every((e) => e.members?.length === 2))
check('Team 1 wins 200 to 72', tfinal.leaderboard.map((e) => `${e.name}:${e.score}`).join(' ') === 'Team 1:200 Team 2:72')
check('ranks are 1 and 2', tfinal.leaderboard.map((e) => e.rank).join(',') === '1,2')
check("the winning team's best guess is a dead-on 100", tfinal.leaderboard[0].bestGuess?.points === 100)
check('exactly one team is yours', tfinal.leaderboard.filter((e) => e.isYou).length === 1)

// =====================================================================
heading('teams: leaving mid-game')

await t.ada.call('PlayAgain')
for (const c of all) await c.until((s) => s.phase === 'Lobby', 'lobby')
await t.ada.call('StartGame')
for (const c of all) await c.until((s) => s.phase === 'Playing', 'start')

await t.kim.connection.invoke('LeaveRoom')
await t.ada.until((s) => s.players.length === 3, 'Kim left')
const afterLeave = t.ada.latest()
check('a leaver is gone from the roster', !afterLeave.players.some((p) => p.name === 'Kim'))
check('the game continues with three', afterLeave.phase === 'Playing')

await t.ada.connection.invoke('LeaveRoom')
await t.grace.until((s) => !s.players.some((p) => p.name === 'Ada'), 'Ada left')
check('host passes to the lowest seat', t.grace.latest().youAreHost === true)

for (const c of all) await c.connection.stop().catch(() => {})

// =====================================================================
console.log(failures.length === 0 ? '\nAll checks passed.' : `\n${failures.length} FAILED:\n  ${failures.join('\n  ')}`)
process.exit(failures.length === 0 ? 0 : 1)
