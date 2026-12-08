import { impostorSession } from './session.ts'
import { useRoomConnection, type RoomConnection } from '../../../shared/useRoomConnection.ts'
import type { RoomState } from './types.ts'

const API_URL = import.meta.env.VITE_API_URL ?? 'http://localhost:5161'
// Each game has its own hub at /hubs/{game id}; see server/DataAccess/GameCatalog.cs.
const HUB_URL = `${API_URL}/hubs/impostor`

export interface ImpostorActions {
  createRoom: (playerName: string) => void
  joinRoom: (code: string, playerName: string) => void
  leaveRoom: () => void
  // Lobby
  setRounds: (rounds: number) => void
  setPack: (pack: string, enabled: boolean) => void
  kickPlayer: (playerId: string) => void
  startGame: () => void
  // Playing
  submitAnswer: (answer: string) => void
  submitVote: (suspectId: string) => void
  skipAbsent: () => void
  nextRound: () => void
  playAgain: () => void
}

export interface ImpostorConnection extends Omit<RoomConnection<RoomState>, 'invoke'> {
  actions: ImpostorActions
}

export function useImpostorConnection(): ImpostorConnection {
  const { invoke, ...connection } = useRoomConnection<RoomState>(HUB_URL, impostorSession)

  // A plain object each render: cheap, and it keeps `invoke` out of anything that could read it
  // during render.
  const actions: ImpostorActions = {
      createRoom: (playerName) => invoke('CreateRoom', playerName),
      joinRoom: (code, playerName) => invoke('JoinRoom', code.toUpperCase(), playerName),
      leaveRoom: () => invoke('LeaveRoom'),
      setRounds: (rounds) => invoke('SetRounds', rounds),
      setPack: (pack, enabled) => invoke('SetPack', pack, enabled),
      kickPlayer: (playerId) => invoke('KickPlayer', playerId),
      startGame: () => invoke('StartGame'),
      submitAnswer: (answer) => invoke('SubmitAnswer', answer),
      submitVote: (suspectId) => invoke('SubmitVote', suspectId),
      skipAbsent: () => invoke('SkipAbsent'),
      nextRound: () => invoke('NextRound'),
      playAgain: () => invoke('PlayAgain'),
  }

  return { ...connection, actions }
}
