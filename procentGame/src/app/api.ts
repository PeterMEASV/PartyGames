/** The two plain HTTP calls the shell makes. Everything in-game goes over a game's own hub. */

export const API_URL: string = import.meta.env.VITE_API_URL ?? 'http://localhost:5161'

/** Mirrors GameInfo in server/DataAccess/GameCatalog.cs. */
export interface GameInfo {
  id: string
  name: string
  tagline: string
  description: string
  minPlayers: number
  maxPlayers: number
  available: boolean
}

/** Mirrors RoomSummary in server/DataAccess/Rooms/RoomSessionService.cs. */
export interface RoomSummary {
  code: string
  game: string
  phase: string
  players: number
  maxPlayers: number
}

export async function fetchGames(): Promise<GameInfo[]> {
  const response = await fetch(`${API_URL}/api/games`)
  if (!response.ok) throw new Error(`games: ${response.status}`)
  return (await response.json()) as GameInfo[]
}

/** Which game a room code belongs to, or null if there is no such room. */
export async function lookupRoom(code: string): Promise<RoomSummary | null> {
  const cleaned = code.trim().toUpperCase()
  if (cleaned.length === 0) return null

  const response = await fetch(`${API_URL}/api/rooms/${encodeURIComponent(cleaned)}`)
  if (response.status === 404) return null
  if (!response.ok) throw new Error(`room: ${response.status}`)
  return (await response.json()) as RoomSummary
}
