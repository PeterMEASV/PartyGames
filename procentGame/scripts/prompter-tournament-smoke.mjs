/**
 * End-to-end smoke test for Prompter's Tournament mode.
 *
 *   node scripts/prompter-tournament-smoke.mjs [http://localhost:5161]
 *
 * Run it against a server started with the fake generator (Prompter__Generator=fake). The fake
 * fight writer always picks corner A, and fails on purpose when a fighter's answers include
 * "glass jaw" — that is how this reaches the retry and coin-flip paths.
 *
 * The checks that matter most: nothing that would tip a vote (the AI's pick, its verdict, the
 * running tally) is sent before the fight is decided, and a bracket always runs to a champion,
 * even when fights fail or a fighter walks out mid-tournament.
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
    fight: () => client.latest()?.round?.tournament?.fight ?? null,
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

async function createAndLock(players, answersFor) {
  for (const c of players) await c.call('SubmitAnswers', ...answersFor(c))
  for (const c of players) await c.until((s) => s.round?.yourStatus === 'Reviewing', 'a ready fighter')
  for (const c of players) await c.call('LockIn')
}

async function presentAll(players) {
  for (let i = 0; i < 12; i++) {
    const state = players[0].latest()
    if (state.round?.stage !== 'Presenting') return
    const presenterId = state.round.presenter.playerId
    const presenter = players.find((c) => c.me().id === presenterId)
    await presenter.call('NextPresentation')
    await settle()
  }
}

/**
 * Plays fights until the tournament is over. `vote(fight, voters)` decides how the room votes;
 * returning false leaves it to the host to close the vote.
 */
async function fightAll(players, host, vote, onDecided = () => {}) {
  const retried = new Set()
  let fights = 0

  for (let guard = 0; guard < 40; guard++) {
    const state = await host.until(
      (s) => s.phase !== 'Playing' || (s.round?.tournament?.fight && s.round.tournament.fight.status !== 'Generating'),
      'a fight to be ready',
    )
    if (state.phase !== 'Playing') return fights

    const fight = state.round.tournament.fight
    if (!fight.decided && fight.status === 'Failed') {
      if (!retried.has(fight.id)) {
        retried.add(fight.id)
        await host.call('RetryFight')
        const again = host.fight()
        check(`a failed fight can be retried (${fight.stage})`, again?.status === 'Generating')
      } else {
        await host.call('HostSkip')
      }
      continue
    }

    if (!fight.decided) {
      fights++
      const inFight = (c) => c.me().id === fight.a.playerId || c.me().id === fight.b.playerId
      const voters = players.filter((c) => !inFight(c))

      for (const c of players) {
        const f = c.fight()
        if (f?.id !== fight.id) continue
        if (f.aiPickId !== null || f.verdict !== null || f.votesA !== null || f.winnerId !== null || f.tieBreak !== null) {
          check(`${c.label} sees nothing that tips the vote before it is decided`, false)
        }
      }

      const fighter = players.find(inFight)
      const why = await fighter.refused('SubmitFightVote', fight.a.playerId)
      if (why === null) check('a fighter cannot vote on their own fight', false)

      if ((await vote(fight, voters)) === false) await host.call('HostSkip')
      await host.until((s) => s.round?.tournament?.fight?.decided || s.phase !== 'Playing', 'the fight to be decided')
    }

    const decided = host.fight()
    if (decided?.decided) {
      onDecided(decided)
      await host.call('NextFight')
    }
  }

  throw new Error('the tournament never finished')
}

const allVoteFor = (corner) => async (fight, voters) => {
  for (const c of voters) {
    if (c.fight()?.canVote) await c.call('SubmitFightVote', fight[corner].playerId)
  }
}

// =====================================================================
heading('lobby')

const ada = connect('Ada')
const grace = connect('Grace')
const sam = connect('Sam')
const kim = connect('Kim')
const lou = connect('Lou')
let all = [ada, grace, sam, kim, lou]
for (const c of all) await c.connection.start()

await ada.call('CreateRoom', 'Ada')
const code = ada.latest().code
console.log(`Room ${code}`)
for (const c of all.slice(1)) await c.call('JoinRoom', code, c.label)
await settle()

check('mode starts as FFA', ada.latest().mode === 'Ffa')
check('only the host picks the mode', (await grace.refused('SetMode', 'Tournament')) !== null)
check('an unknown mode is refused', (await ada.refused('SetMode', 'BattleRoyale')) !== null)
await ada.call('SetMode', 'Tournament')
await ada.call('SetRounds', 2)
await settle()
check('everyone sees the tournament mode', all.every((c) => c.latest().mode === 'Tournament'))

// =====================================================================
heading('tournament 1: create and present')

await ada.call('StartGame')
await settle()
check('round 1 is a tournament', ada.round().mode === 'Tournament')
check('a fighter theme', typeof ada.round().theme === 'string' && ada.round().theme.length > 0)
check('no bracket while creating', all.every((c) => c.round().tournament === null))

// Lou's fights always fail in the fake writer.
await createAndLock(all, (c) =>
  c === lou ? ['glass jaw', 'wet noodle', 'very shy'] : [`${c.label} the Brave`, 'a big spoon', 'yelling loudly'],
)
await ada.until((s) => s.round?.stage === 'Presenting', 'presenting')
check('no bracket while presenting', all.every((c) => c.round().tournament === null))
await presentAll(all)

// =====================================================================
heading('tournament 1: fighting')

await ada.until((s) => s.round?.stage === 'Fighting', 'fighting')
const t = ada.round().tournament
check('every fighter is in the bracket', t.fighters.length === 5)
check('five fighters make a three-round bracket', t.bracket.length === 3)
check('the first round has four positions', t.bracket[0].matches.length === 4)
check(
  'byes are spread so no fight is bye against bye',
  t.bracket[0].matches.every((m) => m.a.playerId !== null || m.b.playerId !== null),
)
check('everyone is in the fighting stage', all.every((c) => c.round().yourStatus === 'Fighting'))
check('the host cannot skip past an undecided fight', (await ada.refused('NextFight')) !== null)

let tieChecked = false
let verdictsSeen = 0
const fights1 = await fightAll(
  all,
  ada,
  async (fight, voters) => {
    if (!tieChecked && voters.length >= 3 && fight.status === 'Ready') {
      // One each way, the rest sit it out: a tie, settled by the AI (the fake always picks A).
      await voters[0].call('SubmitFightVote', fight.a.playerId)
      await voters[1].call('SubmitFightVote', fight.b.playerId)
      tieChecked = true
      return false
    }
    return allVoteFor('b')(fight, voters)
  },
  (fight) => {
    if (fight.verdict) verdictsSeen++
    if (fight.story === null) {
      check(`an unwritten fight still gets a winner (${fight.stage})`, fight.winnerId !== null)
    } else if (fight.tieBreak) {
      check('a tied vote goes to the AI pick', fight.winnerId === fight.aiPickId && fight.winnerId === fight.a.playerId)
    } else {
      check(`the room's majority wins (${fight.stage})`, fight.winnerId === fight.b.playerId)
    }
  },
)
check('at least one fight went to a vote', fights1 > 0)
check('a tie was tested', tieChecked)
check('verdicts are revealed once decided', verdictsSeen > 0)

// =====================================================================
heading('tournament 1: placements')

await ada.until((s) => s.phase === 'Reveal', 'the reveal')
const placements = ada.round().tournament.placements
check('everyone is placed', placements.length === 5)
check(
  'five fighters place 1, 2, 3, 4 and 5',
  JSON.stringify(placements.map((p) => p.place)) === JSON.stringify([1, 2, 3, 4, 5]),
)
check('nobody is scored in a tournament', ada.latest().players.every((p) => p.score === 0))
check('the reveal has no FFA results', ada.round().results === null)

// =====================================================================
heading('tournament 2: someone walks out')

await ada.call('NextRound')
await ada.until((s) => s.round?.number === 2 && s.round.stage === 'Creating', 'round 2')
await createAndLock(all, (c) => [`${c.label} Mk II`, 'rocket boots', 'grumpy'])
await ada.until((s) => s.round?.stage === 'Presenting', 'presenting')
await presentAll(all)
await ada.until((s) => s.round?.stage === 'Fighting', 'fighting')

await kim.connection.invoke('LeaveRoom')
await kim.connection.stop()
all = all.filter((c) => c !== kim)
await settle()
check('the tournament carries on without Kim', ada.latest().phase === 'Playing' && ada.round().stage === 'Fighting')

await fightAll(all, ada, allVoteFor('a'))
await ada.until((s) => s.phase === 'Reveal', 'the reveal')
const placements2 = ada.round().tournament.placements
check('the four who stayed are all placed', placements2.length === 4)
check('there is exactly one champion', placements2.filter((p) => p.place === 1).length === 1)

// =====================================================================
heading('medal table')

await ada.call('NextRound')
await ada.until((s) => s.phase === 'Finished', 'the end')
const end = ada.latest()
check('no points leaderboard in a tournament', end.leaderboard === null)
check('a medal table', Array.isArray(end.medals) && end.medals.length === 4)
check('one gold per tournament', end.medals.reduce((n, m) => n + m.golds, 0) === 2)
check('a champion per tournament', end.champions.length === 2 && end.champions.every((c) => c.name))
check('the medal table is sorted', end.medals.every((m, i, a) => i === 0 || a[i - 1].rank <= m.rank))
check('everyone else sees the same medals', grace.latest().medals?.length === 4)

await ada.call('PlayAgain')
await settle()
check('back in the lobby', ada.latest().phase === 'Lobby')
check('the mode sticks', ada.latest().mode === 'Tournament')

for (const c of all) await c.connection.stop()

console.log(`\n${failures.length === 0 ? 'ALL PASSED' : `${failures.length} FAILED`}`)
for (const f of failures) console.log(`  - ${f}`)
process.exit(failures.length === 0 ? 0 : 1)
