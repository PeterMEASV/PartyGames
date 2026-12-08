import type { ComponentType } from 'react'
import { ImpostorApp } from './impostor/ImpostorApp.tsx'
import { loadSession as loadImpostorSession } from './impostor/game/session.ts'
import { ProcentApp } from './procent/ProcentApp.tsx'
import { PrompterApp } from './prompter/PrompterApp.tsx'
import { loadSession as loadPrompterSession } from './prompter/game/session.ts'
import { loadSession as loadProcentSession } from './procent/game/session.ts'

/** What a browser keeps for a seat in some game, so the landing page can offer to go back. */
export interface StoredSeat {
  roomCode: string
}

/**
 * One entry per game the client can render. The server's catalogue (/api/games) says what
 * exists and whether it is available; this says how to show it. The two are joined on `id`.
 * Adding a game: see docs/ADDING_A_GAME.md.
 */
export interface GameEntry {
  id: string
  /** Route prefix; the room code may follow it: /procent/AB12. */
  path: string
  /** Fallback copy for when the API cannot be reached; the API's copy wins when it can. */
  name: string
  tagline: string
  Component: ComponentType<{ initialCode?: string }>
  /** The seat this tab still holds in this game, if any. */
  getSession: () => StoredSeat | null
}

export const games: GameEntry[] = [
  {
    id: 'procent',
    path: '/procent',
    name: 'Quick Procent',
    tagline: 'One clue. Everyone guesses where it lands.',
    Component: ProcentApp,
    getSession: loadProcentSession,
  },
  {
    id: 'impostor',
    path: '/impostor',
    name: 'The Impostor',
    tagline: 'Everyone answers the same question. One of you never saw it.',
    Component: ImpostorApp,
    getSession: loadImpostorSession,
  },
  {
    id: 'prompter',
    path: '/prompter',
    name: 'Prompter',
    tagline: 'Three tiny answers. One unhinged AI masterpiece.',
    Component: PrompterApp,
    getSession: loadPrompterSession,
  },
]

export function findGame(id: string): GameEntry | undefined {
  return games.find((g) => g.id === id)
}
