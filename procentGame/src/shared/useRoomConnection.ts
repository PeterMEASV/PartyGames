import { useCallback, useEffect, useRef, useState } from 'react'
import {
  HttpTransportType,
  HubConnectionBuilder,
  type HubConnection,
  type IRetryPolicy,
} from '@microsoft/signalr'
import type { Session, SessionStore } from './session.ts'

export type ConnectionStatus = 'connecting' | 'connected' | 'reconnecting' | 'disconnected'

/** Calls a hub method. Every game's actions are built out of this. */
export type Invoke = (method: string, ...args: unknown[]) => void

/**
 * Seats survive a disconnect, so there is no reason to ever stop trying to get back to one.
 * Back off quickly at first, then settle into a steady retry.
 */
const forever: IRetryPolicy = {
  nextRetryDelayInMilliseconds: (context) =>
    [0, 1000, 2000, 5000][context.previousRetryCount] ?? 10000,
}

export interface RoomConnection<TState> {
  status: ConnectionStatus
  room: TState | null
  error: string | null
  /** True while we are trying to walk back into a room we already had a seat in. */
  resuming: boolean
  dismissError: () => void
  /** Stable across renders; each game wraps it in its own typed action object. */
  invoke: Invoke
}

/**
 * The hub connection every game shares: connect, resume the seat this tab holds, take state
 * pushes, and surface errors. A game supplies its hub URL and its session store, and turns the
 * returned `invoke` into its own typed actions; everything else — reconnects, taken-over tabs,
 * expiry — is handled here once.
 */
export function useRoomConnection<TState>(
  hubUrl: string,
  session: SessionStore,
): RoomConnection<TState> {
  const [status, setStatus] = useState<ConnectionStatus>('connecting')
  const [room, setRoom] = useState<TState | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [resuming, setResuming] = useState<boolean>(() => session.load() !== null)
  const connectionRef = useRef<HubConnection | null>(null)

  useEffect(() => {
    const connection = new HubConnectionBuilder()
      // Go straight to a WebSocket rather than negotiate first: behind a load balancer the
      // negotiate request and the socket upgrade can otherwise land on different servers,
      // and a SignalR connection only works when both hit the same process.
      .withUrl(hubUrl, { skipNegotiation: true, transport: HttpTransportType.WebSockets })
      .withAutomaticReconnect(forever)
      .build()

    // Set once another tab claims this seat, so we stop trying to take it back.
    let displaced = false

    connection.on('roomState', (state: TState) => {
      setRoom(state)
      setError(null)
      setResuming(false)
    })

    connection.on('session', (s: Session) => session.save(s))

    connection.on('gameError', (message: string) => setError(message))

    connection.on('sessionExpired', (message: string) => {
      // The seat is really gone, so stop offering to walk back into it.
      session.clear()
      setRoom(null)
      setResuming(false)
      setError(message)
    })

    connection.on('leftRoom', () => {
      session.clear()
      setRoom(null)
    })

    connection.on('takenOver', () => {
      // Another tab claimed this seat. Say so instead of sitting on a view that no longer updates.
      session.clear()
      displaced = true
      setRoom(null)
      setResuming(false)
      setError('Another tab took over this seat.')
    })

    /** On any fresh socket, present the token we kept and ask for our seat back. */
    const resume = () => {
      const stored = session.load()
      if (!stored || displaced) {
        setResuming(false)
        return
      }

      setResuming(true)
      connection.invoke('Resume', stored.token).catch(() => setResuming(false))
    }

    connection.onreconnecting(() => setStatus('reconnecting'))
    connection.onreconnected(() => {
      setStatus('connected')
      resume()
    })
    connection.onclose(() => setStatus('disconnected'))

    connectionRef.current = connection

    let cancelled = false
    connection
      .start()
      .then(() => {
        if (cancelled) return
        setStatus('connected')
        resume()
      })
      .catch(() => {
        if (cancelled) return
        setStatus('disconnected')
        setResuming(false)
        setError('Cannot reach the server. Is the API running?')
      })

    return () => {
      cancelled = true
      connectionRef.current = null
      void connection.stop()
    }
  }, [hubUrl, session])

  const invoke = useCallback<Invoke>((method, ...args) => {
    const connection = connectionRef.current
    if (!connection) {
      setError('Not connected yet.')
      return
    }

    connection.invoke(method, ...args).catch(() => setError('That did not go through. Try again.'))
  }, [])

  const dismissError = useCallback(() => setError(null), [])

  return { status, room, error, resuming, dismissError, invoke }
}
