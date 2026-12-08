/** Mirrors the DTOs in server/API/Contracts.cs. Keep the two in step. */

export type Phase = 'Lobby' | 'Playing' | 'Reveal' | 'Finished'

export type Mode = 'FreeForAll' | 'Teams'

export type Role = 'ClueGiver' | 'Guesser' | 'Spectator'

export type RoundStatus =
  | 'NeedsClue'
  | 'WaitingForGuesses'
  | 'WaitingForClue'
  | 'NeedsGuess'
  | 'WaitingForOthers'
  | 'SittingOut'
  | 'Revealed'

export interface Theme {
  question: string
  lowLabel: string
  highLabel: string
  /** Pack id, e.g. 'food' or 'unhinged'. */
  pack: string
  packName: string
}

/** A theme pack and whether this room has it switched on. */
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
  teamId: string | null
  role: Role | null
  done: boolean | null
  /** Catch-up multiplier applies to them this round (or the next, between rounds). */
  boosted: boolean
}

export interface TeamView {
  id: string
  ordinal: number
  name: string
  score: number
  memberIds: string[]
  boosted: boolean
}

export interface GuessResult {
  playerId: string
  playerName: string
  isYou: boolean
  /** Null when the host skipped an absent player. */
  guess: number | null
  distance: number | null
  points: number
  boosted: boolean
  verdict: string | null
}

export interface GroupResult {
  teamId: string | null
  teamName: string | null
  clueGiverName: string
  clue: string | null
  voided: boolean
  clueGiverPoints: number
  clueGiverBoosted: boolean
  guesses: GuessResult[]
}

export interface RoundView {
  number: number
  theme: Theme
  /** Only ever populated for clue givers, or for everyone once the round is revealed. */
  secretValue: number | null
  yourRole: Role
  yourStatus: RoundStatus
  clue: string | null
  clueGiverName: string | null
  guessesIn: number
  guessesExpected: number
  awaitingAbsent: string[]
  results: GroupResult[] | null
}

export interface BestGuess {
  roundNumber: number
  themeQuestion: string
  clue: string
  guess: number
  actual: number
  points: number
}

export interface LeaderboardEntry {
  rank: number
  name: string
  members: string[] | null
  score: number
  isYou: boolean
  bestGuess: BestGuess | null
}

export interface RoomState {
  code: string
  phase: Phase
  mode: Mode
  totalRounds: number
  packs: PackView[]
  currentRound: number
  youAreHost: boolean
  yourId: string
  maxPlayers: number
  minRounds: number
  maxRounds: number
  maxRoundPoints: number
  catchUpGap: number
  catchUpMultiplier: number
  players: PlayerView[]
  teams: TeamView[]
  round: RoundView | null
  leaderboard: LeaderboardEntry[] | null
}
