import { createSessionStore } from '../../../shared/session.ts'

/** Quick Procent's seat, keyed so it can never resume into another game. */
export const procentSession = createSessionStore('quick-procent.session')

export const loadSession = procentSession.load
