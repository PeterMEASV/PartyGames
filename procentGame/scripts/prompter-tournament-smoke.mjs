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
    const presenterId = state.round.presenterIntro.playerId
    const presenter = players.find((c) => c.me().id === presenterId)
    if (!state.round.presenterIntro.shown) await presenter.call('ShowPresentation')
    await presenter.call('NextPresentation')
    await settle()
  }
}

/**
 * Plays fights until the tournament is over. `vote(fight, voters)` decides how the room votes;
 * returning false leaves it to the host to close the vote.
 */
let overviews = 0

async function fightAll(players, host, vote, onDecided = () => {}) {
  const retried = new Set()
  let fights = 0

  for (let guard = 0; guard < 40; guard++) {
    const state = await host.until(
      (s) =>
        s.phase !== 'Playing' ||
        s.round?.tournament?.overview ||
        (s.round?.tournament?.fight && s.round.tournament.fight.status !== 'Generating'),
      'a fight to be ready',
    )
    if (state.phase !== 'Playing') return fights

    if (state.round.tournament.overview) {
      overviews++
      if (players.some((c) => c.fight() !== null)) check('no fight is sent while the bracket is up', false)
      const watcher = players.find((c) => c !== host)
      if ((await watcher.refused('StartBracketRound')) === null) check('only the host starts a bracket round', false)
      await host.call('StartBracketRound')
      continue
    }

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
check('the tournament opens on the draw', ada.round().tournament.overview && ada.round().tournament.fight === null)
check('nobody can vote on the draw', (await grace.refused('SubmitFightVote', t.fighters[0].playerId)) !== null)
check('the host cannot skip past an undecided fight', (await ada.refused('NextFight')) !== null)

let tieChecked = false
let verdictsSeen = 0
const overviewsBefore = overviews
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
// Five fighters: the draw, then the semifinals, then the third-place match and final together.
check('the bracket is shown before each round', overviews - overviewsBefore === 3)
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

const revealed = ada.round().tournament
const openable = [...revealed.bracket.flatMap((r) => r.matches), revealed.thirdPlace].filter((m) => m?.recapId != null)
check('fights in the bracket can be opened', openable.length > 0)
check(
  'every openable fight has its recap',
  openable.every((m) => revealed.recaps.some((r) => r.id === m.recapId)),
)
check('byes cannot be opened', revealed.bracket[0].matches.filter((m) => m.walkover && (m.a.playerId === null || m.b.playerId === null)).every((m) => m.recapId === null))
const told = revealed.recaps.find((r) => r.story !== null)
check('a recap has both fighters, their pictures and the fight', !!told && !!told.a.imageUrl && !!told.b.imageUrl && !!told.imageUrl && !!told.a.description)
check('a recap says who won', revealed.recaps.every((r) => r.winnerName !== null))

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
check('Kim is out of the running', !ada.round().tournament.fighters.some((f) => f.playerName === 'Kim'))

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
// Kim left, taking any medals with them off the table, so gold count only up to two.
const kimWon = ada.states.some((s) => s.round?.number === 1 && s.round.tournament?.placements?.some((p) => p.place === 1 && p.playerName === 'Kim'))
check('one gold per tournament, for those still here', end.medals.reduce((n, m) => n + m.golds, 0) === (kimWon ? 1 : 2))
check('a champion per tournament, even one who left', end.champions.length === 2 && end.champions.every((c) => c.name))
if (kimWon) check('a champion who left keeps their name', end.champions[0].name === 'Kim')
check('the medal table is sorted', end.medals.every((m, i, a) => i === 0 || a[i - 1].rank <= m.rank))
check('everyone else sees the same medals', grace.latest().medals?.length === 4)

const gallery = end.gallery
check('the gallery has every tournament', gallery?.length === 2 && gallery.every((g) => g.mode === 'Tournament'))
check('each tournament in the gallery has its bracket and fights', gallery.every((g) => g.tournament?.recaps?.length > 0))
check('each tournament in the gallery has all its fighters', gallery[0].tournament.fighters.length === 5 && gallery[1].tournament.fighters.length === 5)
const kimsFighter = gallery[1].tournament.fighters.find((f) => f.playerName === 'Kim')
check('a player who left is still credited in the gallery', !!kimsFighter && kimsFighter.title.length > 0)
check('and their picture is still there', !!kimsFighter?.imageUrl && (await fetch(`${apiUrl}${kimsFighter.imageUrl}`)).ok)
check('their fights are still in the record', gallery.every((g) => g.tournament.recaps.every((r) => r.a.playerName !== 'Someone who left' && r.b.playerName !== 'Someone who left')))
check('the bracket still names them', JSON.stringify(gallery[1].tournament.bracket).includes('"Kim"'))
const picture = gallery[1].tournament.recaps.find((r) => r.imageUrl)?.imageUrl
const fetched = picture ? await fetch(`${apiUrl}${picture}`) : null
check('a fight picture from the gallery loads', fetched?.ok === true)

await ada.call('PlayAgain')
await settle()
check('back in the lobby', ada.latest().phase === 'Lobby')
check('the mode sticks', ada.latest().mode === 'Tournament')

for (const c of all) await c.connection.stop()

// =====================================================================
heading('two players: the AI judges')

const pat = connect('Pat')
const max = connect('Max')
for (const c of [pat, max]) await c.connection.start()
await pat.call('CreateRoom', 'Pat')
await max.call('JoinRoom', pat.latest().code, 'Max')
await settle()

check('FFA still needs three', pat.latest().minPlayers === 3)
check('FFA will not start with two', (await pat.refused('StartGame')) !== null)
await pat.call('SetMode', 'Tournament')
await pat.call('SetRounds', 1)
await settle()
check('a tournament needs only two', pat.latest().minPlayers === 2)
await pat.call('StartGame')
await settle()
check('a tournament starts with two', pat.latest().phase === 'Playing')

const duo = [pat, max]
await createAndLock(duo, (c) => [`${c.label} the Bold`, 'a rubber chicken', 'sneaky'])
await pat.until((s) => s.round?.stage === 'Presenting', 'presenting')
await presentAll(duo)
await pat.until((s) => s.round?.tournament?.overview, 'the draw')
await pat.call('StartBracketRound')
await pat.until((s) => s.round?.tournament?.fight?.status === 'Ready', 'the one fight to be written')
await settle()

const duel = pat.fight()
check('the only fight is the final', duel.stage === 'Final')
check('nobody is asked to vote', duel.votesExpected === 0 && !duel.canVote && !max.fight().canVote)
check('it waits for the host instead of deciding on its own', !duel.decided)
check('the AI pick is still hidden', duel.aiPickId === null && duel.verdict === null)
check('only the host reveals it', (await max.refused('HostSkip')) !== null)

await pat.call('HostSkip')
const judged = pat.fight()
check('revealing decides it', judged.decided)
check('the AI picked the winner', judged.winnerId === judged.aiPickId && judged.winnerId === judged.a.playerId)
check('the verdict is out', typeof judged.verdict === 'string' && judged.verdict.length > 0)

await pat.call('NextFight')
await pat.until((s) => s.phase === 'Reveal', 'the reveal')
check(
  'two fighters place 1 and 2',
  JSON.stringify(pat.round().tournament.placements.map((p) => p.place)) === JSON.stringify([1, 2]),
)
check('no third-place match with two', pat.round().tournament.thirdPlace === null)

await pat.call('NextRound')
await pat.until((s) => s.phase === 'Finished', 'the end')
check('a medal table for two', pat.latest().medals?.length === 2)

await pat.call('PlayAgain')
await settle()
await pat.call('StartGame')
await settle()
await max.connection.invoke('LeaveRoom')
await settle()
check('down to one, it goes back to the lobby', pat.latest().phase === 'Lobby')

for (const c of duo) await c.connection.stop()

console.log(`\n${failures.length === 0 ? 'ALL PASSED' : `${failures.length} FAILED`}`)
for (const f of failures) console.log(`  - ${f}`)
process.exit(failures.length === 0 ? 0 : 1)
