/**
 * Proves the game actually lives in the database and not in server memory.
 *
 *   node scripts/restart-check.mjs setup     # play a round, remember the tokens
 *   <restart the API>
 *   node scripts/restart-check.mjs verify    # resume both seats, check nothing was lost
 */
import { HubConnectionBuilder } from '@microsoft/signalr'
import { readFileSync, writeFileSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join } from 'node:path'

const phase = process.argv[2]
const apiUrl = process.argv[3] ?? 'http://localhost:5161'
const hubUrl = `${apiUrl}/hubs/procent`
const statePath = join(tmpdir(), 'quick-procent-restart-check.json')

const failures = []
const check = (label, ok) => {
  console.log(`${ok ? 'PASS' : 'FAIL'}  ${label}`)
  if (!ok) failures.push(label)
}

function connect() {
  const connection = new HubConnectionBuilder().withUrl(hubUrl).build()
  const client = { connection, states: [], session: null, latest: () => client.states.at(-1) }
  connection.on('roomState', (s) => client.states.push(s))
  connection.on('session', (s) => (client.session = s))
  connection.on('gameError', (m) => console.log(`  error: ${m}`))
  connection.on('sessionExpired', (m) => console.log(`  expired: ${m}`))
  return client
}

const waitFor = (client, predicate, label) =>
  new Promise((resolve, reject) => {
    const timer = setTimeout(() => reject(new Error(`timed out waiting for ${label}`)), 10000)
    const poll = setInterval(() => {
      const state = client.latest()
      if (state && predicate(state)) {
        clearTimeout(timer)
        clearInterval(poll)
        resolve(state)
      }
    }, 25)
  })

if (phase === 'setup') {
  const a = connect()
  const b = connect()
  await a.connection.start()
  await b.connection.start()

  await a.connection.invoke('CreateRoom', 'Ada')
  const room = await waitFor(a, (s) => s.code, 'room')
  await b.connection.invoke('JoinRoom', room.code, 'Grace')
  await waitFor(a, (s) => s.players.length === 2, 'both players')

  await a.connection.invoke('StartRound')
  const clue = await waitFor(a, (s) => s.phase === 'ClueGiving', 'clue phase')
  await a.connection.invoke('SubmitClue', 'a clue that survives restarts')
  await waitFor(b, (s) => s.phase === 'Guessing', 'guess phase')
  await b.connection.invoke('SubmitGuess', clue.round.secretValue)
  const reveal = await waitFor(a, (s) => s.phase === 'Reveal', 'reveal')

  writeFileSync(
    statePath,
    JSON.stringify({
      code: room.code,
      tokens: [a.session.token, b.session.token],
      totalScore: reveal.totalScore,
      roundsPlayed: reveal.roundsPlayed,
      clue: reveal.round.clue,
      secretValue: reveal.round.secretValue,
    }),
  )

  await a.connection.stop()
  await b.connection.stop()

  console.log(`Room ${room.code}: scored ${reveal.totalScore} over ${reveal.roundsPlayed} round(s).`)
  console.log(`State written to ${statePath}. Restart the API, then run: node scripts/restart-check.mjs verify`)
  process.exit(0)
}

if (phase === 'verify') {
  const saved = JSON.parse(readFileSync(statePath, 'utf8'))
  console.log(`Resuming room ${saved.code} after restart…\n`)

  const clients = []
  for (const token of saved.tokens) {
    const client = connect()
    await client.connection.start()
    await client.connection.invoke('Resume', token)
    await waitFor(client, (s) => s.code === saved.code, 'resume')
    clients.push(client)
  }

  const [a, b] = clients.map((c) => c.latest())

  check('the room survived the restart', a.code === saved.code)
  check('the score survived', a.totalScore === saved.totalScore)
  check('the round count survived', a.roundsPlayed === saved.roundsPlayed)
  check('the last round is still readable', a.round.clue === saved.clue)
  check('the revealed value survived', a.round.secretValue === saved.secretValue)
  check('both seats were reclaimed by token', a.players.length === 2 && b.players.length === 2)
  check('both players are connected again', a.players.every((p) => p.isConnected))
  check(
    'names survived',
    a.players.map((p) => p.name).sort().join(',') === 'Ada,Grace',
  )

  // The round after a restart must still keep the secret one-sided.
  await clients[0].connection.invoke('StartRound')
  const next = await waitFor(clients[0], (s) => s.phase === 'ClueGiving', 'next round')
  const other = clients[1].latest()
  check(
    'secrecy still holds after a restart',
    next.round.youAreClueGiver
      ? typeof next.round.secretValue === 'number' && other.round.secretValue === null
      : next.round.secretValue === null && typeof other.round.secretValue === 'number',
  )

  for (const client of clients) await client.connection.stop()

  console.log(failures.length === 0 ? '\nAll checks passed.' : `\n${failures.length} FAILED`)
  process.exit(failures.length === 0 ? 0 : 1)
}

console.error('Usage: node scripts/restart-check.mjs setup|verify [apiUrl]')
process.exit(2)
