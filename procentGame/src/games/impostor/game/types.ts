/** Mirrors the DTOs in server/API/Games/Impostor/ImpostorContracts.cs. Keep the two in step. */

export type Phase = 'Lobby' | 'Playing' | 'Reveal' | 'Finished'

export type Stage = 'Answering' | 'Voting'

/** What shape the answer takes. Drives which input the client offers. */
export type AnswerFormat = 'Name' | 'Number' | 'Emoji' | 'Text'

export type RoundStatus =
  | 'NeedsAnswer'
  | 'WaitingForAnswers'
  | 'NeedsVote'
  | 'WaitingForVotes'
  | 'Revealed'
  | 'Voided'

export interface PackView {
  id: string
  name: string
  description: string
  count: number
  enabled: boolean
}

export interface PlayerView {
  id: string
  name: string
  isYou: boolean
  isHost: boolean
  isConnected: boolean
  score: number
  done: boolean | null
}

export interface AnswerView {
  playerId: string
  playerName: string
  isYou: boolean
  text: string | null
  skipped: boolean
}

export interface VoteView {
  voterId: string
  voterName: string
  suspectId: string | null
  suspectName: string | null
  skipped: boolean
}

export interface AwardView {
  playerId: string
  playerName: string
  isYou: boolean
  points: number
  reason: string
}

export interface RoundView {
  number: number
  /** Null for exactly one person, for exactly one stage: the impostor while answering. */
  prompt: string | null
  packName: string
  stage: Stage
  /** Only ever true in your own payload, if you are the impostor. */
  youAreImpostor: boolean
  answerFormat: AnswerFormat
  emojiCount: number
  answerHint: string
  answerPlaceholder: string
  yourStatus: RoundStatus
  answersIn: number
  answersExpected: number
  votesIn: number
  votesExpected: number
  awaitingAbsent: string[]
  /** Everyone's answers, from the voting stage onward. Null while answering. */
  answers: AnswerView[] | null
  impostorId: string | null
  impostorName: string | null
  caught: boolean | null
  voided: boolean
  votes: VoteView[] | null
  awards: AwardView[] | null
}

export interface LeaderboardEntry {
  rank: number
  name: string
  score: number
  isYou: boolean
  timesImpostor: number
  timesSpotted: number
}

export interface RoomState {
  code: string
  game: string
  phase: Phase
  totalRounds: number
  packs: PackView[]
  currentRound: number
  youAreHost: boolean
  yourId: string
  minPlayers: number
  maxPlayers: number
  minRounds: number
  maxRounds: number
  players: PlayerView[]
  round: RoundView | null
  leaderboard: LeaderboardEntry[] | null
}
