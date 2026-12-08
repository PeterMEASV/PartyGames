import { createSessionStore } from '../../../shared/session.ts'

/** The Impostor's seat, keyed so it can never resume into another game. */
export const impostorSession = createSessionStore('impostor.session')

export const loadSession = impostorSession.load
