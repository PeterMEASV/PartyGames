import { prompterSession } from './session.ts'
import { API_URL } from '../../../app/api.ts'
import { useRoomConnection, type RoomConnection } from '../../../shared/useRoomConnection.ts'
import type { Mode, RoomState } from './types.ts'

// Each game has its own hub at /hubs/{game id}; see server/DataAccess/GameCatalog.cs.
const HUB_URL = `${API_URL}/hubs/prompter`

/** Pictures come back as paths on the API; the client may be served from somewhere else. */
export function imageSrc(imageUrl: string): string {
  return `${API_URL}${imageUrl}`
}

export interface PrompterActions {
  createRoom: (playerName: string) => void
  joinRoom: (code: string, playerName: string) => void
  leaveRoom: () => void
  // Lobby
  setRounds: (rounds: number) => void
  setMode: (mode: Mode) => void
  kickPlayer: (playerId: string) => void
  startGame: () => void
  // Creating
  submitAnswers: (answers: [string, string, string]) => void
  reroll: () => void
  retry: () => void
  lockIn: () => void
  // Presenting and voting
  showPresentation: () => void
  nextPresentation: () => void
  submitVote: (targetId: string) => void
  // Tournament
  submitFightVote: (pickId: string) => void
  startBracketRound: () => void
  nextFight: () => void
  retryFight: () => void
  hostSkip: () => void
  nextRound: () => void
  playAgain: () => void
}

export interface PrompterConnection extends Omit<RoomConnection<RoomState>, 'invoke'> {
  actions: PrompterActions
}

export function usePrompterConnection(): PrompterConnection {
  const { invoke, ...connection } = useRoomConnection<RoomState>(HUB_URL, prompterSession)

  const actions: PrompterActions = {
    createRoom: (playerName) => invoke('CreateRoom', playerName),
    joinRoom: (code, playerName) => invoke('JoinRoom', code.toUpperCase(), playerName),
    leaveRoom: () => invoke('LeaveRoom'),
    setRounds: (rounds) => invoke('SetRounds', rounds),
    setMode: (mode) => invoke('SetMode', mode),
    kickPlayer: (playerId) => invoke('KickPlayer', playerId),
    startGame: () => invoke('StartGame'),
    submitAnswers: ([a, b, c]) => invoke('SubmitAnswers', a, b, c),
    reroll: () => invoke('Reroll'),
    retry: () => invoke('Retry'),
    lockIn: () => invoke('LockIn'),
    showPresentation: () => invoke('ShowPresentation'),
    nextPresentation: () => invoke('NextPresentation'),
    submitVote: (targetId) => invoke('SubmitVote', targetId),
    submitFightVote: (pickId) => invoke('SubmitFightVote', pickId),
    startBracketRound: () => invoke('StartBracketRound'),
    nextFight: () => invoke('NextFight'),
    retryFight: () => invoke('RetryFight'),
    hostSkip: () => invoke('HostSkip'),
    nextRound: () => invoke('NextRound'),
    playAgain: () => invoke('PlayAgain'),
  }

  return { ...connection, actions }
}
