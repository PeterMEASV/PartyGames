/** Mirrors the DTOs in server/API/Games/Prompter/PrompterContracts.cs. Keep the two in step. */

export type Phase = 'Lobby' | 'Playing' | 'Reveal' | 'Finished'

export type Mode = 'Ffa' | 'Tournament'

export type Stage = 'Creating' | 'Presenting' | 'Voting' | 'Fighting'

export type RoundStatus =
  | 'NeedsAnswers'
  | 'Generating'
  | 'Reviewing'
  | 'Failed'
  | 'LockedIn'
  | 'Presenting'
  | 'Watching'
  | 'NeedsVote'
  | 'Voted'
  | 'NothingToVoteFor'
  | 'Fighting'
  | 'Revealed'

export interface PlayerView {
  id: string
  name: string
  isYou: boolean
  isHost: boolean
  isConnected: boolean
  score: number
  done: boolean | null
}

/** An idea as the room sees it, once it has gone up on screen. */
export interface IdeaView {
  playerId: string
  playerName: string
  isYou: boolean
  answers: string[]
  title: string
  description: string
  /** Relative to the API. Null when the picture never came out. */
  imageUrl: string | null
  rerolled: boolean
}

/** Your own entry while creating. Nobody else sees any of it until it is presented. */
export interface MyEntryView {
  answers: string[]
  status: 'Generating' | 'Ready' | 'Failed'
  pendingKind: 'Full' | 'ImageOnly'
  title: string | null
  description: string | null
  imageUrl: string | null
  failure: string | null
  rerolled: boolean
  locked: boolean
  canReroll: boolean
  canRetry: boolean
  canEditAnswers: boolean
  canLockIn: boolean
}

export interface ResultView {
  playerId: string
  playerName: string
  isYou: boolean
  title: string
  imageUrl: string | null
  votes: number
  points: number
  isWinner: boolean
  votedBy: string[]
}

export interface PresenterIntro {
  playerId: string
  playerName: string
  isYou: boolean
  shown: boolean
}

export interface RoundView {
  number: number
  mode: Mode
  theme: string
  questions: string[]
  stage: Stage
  yourStatus: RoundStatus
  yourEntry: MyEntryView | null
  lockedIn: number
  players: number
  /** Who is presenting, even while their idea is still behind the intro card. */
  presenterIntro: PresenterIntro | null
  /** The idea itself, once the presenter has shown it. */
  presenter: IdeaView | null
  presenterNumber: number
  presenterCount: number
  /** Voting and after: every idea in the running, in presentation order. */
  ideas: IdeaView[] | null
  yourVote: string | null
  votesIn: number
  votesExpected: number
  awaitingAbsent: string[]
  results: ResultView[] | null
  winnerName: string | null
  /** Tournament, once the fighting starts. */
  tournament: TournamentView | null
}

// --- tournament ---------------------------------------------------------

export interface FighterView {
  playerId: string
  playerName: string
  isYou: boolean
  title: string
  description: string | null
  imageUrl: string | null
}

/** One side of a bracket position: not decided yet (known false), a bye (no playerId), or a fighter. */
export interface BracketSide {
  known: boolean
  playerId: string | null
  name: string | null
}

export interface BracketMatch {
  a: BracketSide
  b: BracketSide
  winnerId: string | null
  decided: boolean
  isCurrent: boolean
  walkover: boolean
  /** Once the tournament is over: the fight to open from here, in TournamentView.recaps. */
  recapId: number | null
}

export interface BracketRound {
  name: string
  matches: BracketMatch[]
}

export interface FightView {
  id: number
  stage: string
  a: FighterView | null
  b: FighterView | null
  status: 'Generating' | 'Ready' | 'Failed'
  title: string | null
  story: string | null
  imageUrl: string | null
  failure: string | null
  youAreFighting: boolean
  canVote: boolean
  yourPick: string | null
  votesIn: number
  votesExpected: number
  decided: boolean
  // Only once decided.
  winnerId: string | null
  winnerName: string | null
  votesA: number | null
  votesB: number | null
  aiPickId: string | null
  aiPickName: string | null
  verdict: string | null
  tieBreak: boolean | null
}

export interface PlacementView {
  place: number
  playerId: string
  playerName: string
  isYou: boolean
  title: string | null
  imageUrl: string | null
}

export interface TournamentView {
  fighters: FighterView[]
  bracket: BracketRound[]
  thirdPlace: BracketMatch | null
  /** Null on the bracket overview too: the fight is being written, but is not on screen yet. */
  fight: FightView | null
  /** The room is looking at the bracket before a round; nextRoundName is that round. */
  overview: boolean
  nextRoundName: string | null
  /** Reveal only, best first. */
  placements: PlacementView[] | null
  /** Reveal only: every fight that was fought. */
  recaps: FightRecap[] | null
}

export interface FightRecap {
  id: number
  stage: string
  a: FighterView
  b: FighterView
  title: string | null
  story: string | null
  imageUrl: string | null
  winnerId: string | null
  winnerName: string | null
  votesA: number
  votesB: number
  aiPickName: string | null
  verdict: string | null
}

/** One round, looked back on once the game is over. */
export interface GalleryRound {
  number: number
  mode: Mode
  theme: string
  /** FFA: every idea that went up on screen. Empty in a tournament. */
  ideas: IdeaView[]
  tournament: TournamentView | null
}

export interface MedalEntry {
  rank: number
  name: string
  isYou: boolean
  golds: number
  silvers: number
  bronzes: number
}

export interface Champion {
  round: number
  theme: string
  name: string
}

export interface LeaderboardEntry {
  rank: number
  name: string
  score: number
  isYou: boolean
  votesReceived: number
  roundsWon: number
}

export interface RoomState {
  code: string
  game: string
  mode: Mode
  phase: Phase
  totalRounds: number
  currentRound: number
  youAreHost: boolean
  yourId: string
  minPlayers: number
  maxPlayers: number
  minRounds: number
  maxRounds: number
  maxAnswerWords: number
  maxAnswerLength: number
  maxWordLength: number
  pointsPerVote: number
  winnerBonus: number
  players: PlayerView[]
  round: RoundView | null
  /** FFA, finished only. */
  leaderboard: LeaderboardEntry[] | null
  /** Tournament, finished only. */
  medals: MedalEntry[] | null
  champions: Champion[] | null
  /** Finished only: every round of the game. */
  gallery: GalleryRound[] | null
}
