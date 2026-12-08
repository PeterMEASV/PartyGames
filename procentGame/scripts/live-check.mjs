/**
 * The quickest possible "are broadcasts working?" check against a running API.
 *
 *   node scripts/live-check.mjs [https://friendship-game-server.fly.dev]
 *
 * Two clients: one creates a room, the other joins. If the first client is PUSHED the join
 * without asking for anything, live updates work. If it is not, players are landing on
 * different server instances (see the fly.toml notes) — the game would then only look right
 * after a reload.
 */
import { HttpTransportType, HubConnectionBuilder } from '@microsoft/signalr'

const apiUrl = process.argv[2] ?? 'http://localhost:5161'
const hub = `${apiUrl}/hubs/procent`
const pause = (ms) => new Promise((r) => setTimeout(r, ms))

function client() {
  const connection = new HubConnectionBuilder()
    .withUrl(hub, { skipNegotiation: true, transport: HttpTransportType.WebSockets })
    .build()
  const states = []
  connection.on('roomState', (s) => states.push(s))
  connection.on('gameError', (m) => console.log('  error:', m))
  return { connection, states, latest: () => states[states.length - 1] }
}

const a = client()
const b = client()
await a.connection.start()
await b.connection.start()

await a.connection.invoke('CreateRoom', 'LiveA')
await pause(800)
const code = a.latest()?.code
console.log(`room ${code} on ${apiUrl}`)

const before = a.states.length
await b.connection.invoke('JoinRoom', code, 'LiveB')
await pause(1500)

const pushed = a.states.length > before && a.latest()?.players.length === 2
console.log(pushed ? 'PASS  the join was pushed to the other client live' : 'FAIL  the other client was not told about the join')

await b.connection.invoke('LeaveRoom')
await pause(800)
const left = a.latest()?.players.length === 1
console.log(left ? 'PASS  the leave was pushed live too' : 'FAIL  the leave was not pushed')

await a.connection.invoke('LeaveRoom')
await pause(300)
await a.connection.stop()
await b.connection.stop()
process.exit(pushed && left ? 0 : 1)
