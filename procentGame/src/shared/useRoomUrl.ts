import { useEffect, useRef } from 'react'
import { useLocation, useNavigate } from 'react-router'

/**
 * Keeps the address bar on the room you are in — /prompter/AB12 — so it can be copied as an
 * invite and survives a refresh. Leaving (or being removed) puts it back to /prompter, so the
 * page does not then offer to rejoin a room you just left. Arriving on an invite link and not
 * being in a room yet leaves the URL alone: that code is the invite.
 */
export function useRoomUrl(basePath: string, code: string | null) {
  const navigate = useNavigate()
  const { pathname } = useLocation()
  const wasInRoom = useRef(false)

  useEffect(() => {
    if (code !== null) {
      wasInRoom.current = true
      const target = `${basePath}/${code}`
      if (pathname !== target) navigate(target, { replace: true })
    } else if (wasInRoom.current) {
      wasInRoom.current = false
      if (pathname !== basePath) navigate(basePath, { replace: true })
    }
  }, [basePath, code, pathname, navigate])
}

/** The full link that drops someone straight onto the join screen for this room. */
export function inviteUrl(basePath: string, code: string): string {
  return `${window.location.origin}${basePath}/${code}`
}
