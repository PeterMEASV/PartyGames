import { createSessionStore } from '../../../shared/session.ts'

/** Prompter's seat, keyed so it can never resume into another game. */
export const prompterSession = createSessionStore('prompter.session')

export const loadSession = prompterSession.load
