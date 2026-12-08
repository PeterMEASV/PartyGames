/** What a browser keeps so it can reclaim its seat. Mirrors SessionDto on the server. */
export interface Session {
  token: string
  roomCode: string
}

export interface SessionStore {
  load: () => Session | null
  save: (session: Session) => void
  clear: () => void
}

/**
 * A per-game seat store.
 *
 * The token lives in sessionStorage, which makes a tab the unit of identity: a reload or a
 * dropped socket keeps your seat, but a second tab is a second player. localStorage would be
 * shared across tabs, so opening one would silently steal the seat from the other.
 *
 * Each game passes its own key, so a seat in one game can never resume into another.
 */
export function createSessionStore(storageKey: string): SessionStore {
  const store = () => sessionStorage

  return {
    load() {
      try {
        const raw = store().getItem(storageKey)
        if (!raw) return null

        const parsed: unknown = JSON.parse(raw)
        if (
          typeof parsed === 'object' &&
          parsed !== null &&
          typeof (parsed as Session).token === 'string' &&
          typeof (parsed as Session).roomCode === 'string'
        ) {
          return parsed as Session
        }
      } catch {
        // Private mode, cleared storage, or something we did not write. Start fresh.
      }

      return null
    },

    save(session) {
      try {
        store().setItem(storageKey, JSON.stringify(session))
      } catch {
        // Storage is unavailable — the game still works, it just cannot survive a reload.
      }
    },

    clear() {
      try {
        store().removeItem(storageKey)
      } catch {
        // Nothing to do.
      }
    },
  }
}
