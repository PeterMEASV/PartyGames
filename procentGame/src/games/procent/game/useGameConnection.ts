import { procentSession } from './session.ts'
import { useRoomConnection, type RoomConnection } from '../../../shared/useRoomConnection.ts'
import type { Mode, RoomState } from './types.ts'

const API_URL = import.meta.env.VITE_API_URL ?? 'http://localhost:5161'
// Each game has its own hub at /hubs/{game id}; see server/DataAccess/GameCatalog.cs.
const HUB_URL = `${API_URL}/hubs/procent`

export interface GameActions {
  createRoom: (playerName: string) => void
  joinRoom: (code: string, playerName: string) => void
  leaveRoom: () => void
  // Lobby
  setMode: (mode: Mode) => void
  setRounds: (rounds: number) => void
  setPack: (pack: string, enabled: boolean) => void
  shuffleTeams: () => void
  chooseTeam: (ordinal: number) => void
  kickPlayer: (playerId: string) => void
  startGame: () => void
  // Playing
  submitClue: (clue: string) => void
  submitGuess: (guess: number) => void
  skipAbsent: () => void
  nextRound: () => void
  playAgain: () => void
}

export interface GameConnection extends Omit<RoomConnection<RoomState>, 'invoke'> {
  actions: GameActions
}

export function useGameConnection(): GameConnection {
  const { invoke, ...connection } = useRoomConnection<RoomState>(HUB_URL, procentSession)

  // A plain object each render: cheap, and it keeps `invoke` out of anything that could read it
  // during render.
  const actions: GameActions = {
      createRoom: (playerName) => invoke('CreateRoom', playerName),
      joinRoom: (code, playerName) => invoke('JoinRoom', code.toUpperCase(), playerName),
      leaveRoom: () => invoke('LeaveRoom'),
      setMode: (mode) => invoke('SetMode', mode),
      setRounds: (rounds) => invoke('SetRounds', rounds),
      setPack: (pack, enabled) => invoke('SetPack', pack, enabled),
      shuffleTeams: () => invoke('ShuffleTeams'),
      chooseTeam: (ordinal) => invoke('ChooseTeam', ordinal),
      kickPlayer: (playerId) => invoke('KickPlayer', playerId),
      startGame: () => invoke('StartGame'),
      submitClue: (clue) => invoke('SubmitClue', clue),
      submitGuess: (guess) => invoke('SubmitGuess', guess),
      skipAbsent: () => invoke('SkipAbsent'),
      nextRound: () => invoke('NextRound'),
      playAgain: () => invoke('PlayAgain'),
  }

  return { ...connection, actions }
}
