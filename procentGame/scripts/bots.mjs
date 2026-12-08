/**
 * Fills a room with bots so one person can try the game from a single browser tab.
 *
 *   node scripts/bots.mjs <ROOM CODE> [count=3] [http://localhost:5161]
 *
 * Each bot joins, then plays whatever the round asks of it: a clue when it is the clue giver,
 * a random guess when it is guessing. Bots never touch host controls, so you keep the wheel.
 * Ctrl+C makes them leave cleanly.
 */
import { HubConnectionBuilder } from '@microsoft/signalr'

const [, , code, countArg = '3', apiUrl = 'http://localhost:5161'] = process.argv
if (!code) {
  console.error('Usage: node scripts/bots.mjs <ROOM CODE> [count] [apiUrl]')
  process.exit(2)
}

const names = ['Botty', 'Roberta', 'Clanker', 'Bleep', 'Servo', 'Gizmo', 'Unit 7', 'Tinny', 'Cog', 'Sprocket']
const count = Math.min(Number(countArg), names.length)
const clues = ['soup', 'a Tuesday', 'jazz', 'IKEA', 'my uncle', 'the moon', 'lukewarm tea', 'a raccoon', 'tax season', 'velcro']

const bots = []

for (let i = 0; i < count; i++) {
  const name = names[i]
  const connection = new HubConnectionBuilder().withUrl(`${apiUrl}/hubs/procent`).withAutomaticReconnect().build()
  let lastStatus = null

  connection.on('gameError', (m) => console.log(`[${name}] refused: ${m}`))
  connection.on('leftRoom', () => console.log(`[${name}] left the room`))

  connection.on('roomState', (state) => {
    const round = state.round
    const status = round ? `${state.phase}:${round.number}:${round.yourStatus}` : state.phase
    if (status !== lastStatus) {
      console.log(`[${name}] ${status}`)
      lastStatus = status
    }

    if (!round || state.phase !== 'Playing') return

    // A little delay so a human watching sees the state change rather than an instant reply.
    if (round.yourStatus === 'NeedsClue') {
      const clue = clues[Math.floor(Math.random() * clues.length)]
      setTimeout(() => connection.invoke('SubmitClue', clue).catch(() => {}), 1200)
    } else if (round.yourStatus === 'NeedsGuess') {
      const guess = Math.floor(Math.random() * 101)
      setTimeout(() => connection.invoke('SubmitGuess', guess).catch(() => {}), 1500 + i * 400)
    }
  })

  await connection.start()
  await connection.invoke('JoinRoom', code, name)
  bots.push({ name, connection })
}

console.log(`${bots.length} bot(s) in room ${code}. Ctrl+C to send them home.`)

process.on('SIGINT', async () => {
  for (const bot of bots) {
    await bot.connection.invoke('LeaveRoom').catch(() => {})
    await bot.connection.stop().catch(() => {})
  }
  process.exit(0)
})
