import { useEffect, useState } from 'react'
import { inviteUrl } from './useRoomUrl.ts'

interface InviteLinkProps {
  basePath: string
  code: string
  gameName: string
}

/**
 * One tap to pass the room on. Phones get the system share sheet (straight into a group chat);
 * everything else copies the link. Anyone opening it only has to type their name.
 */
export function InviteLink({ basePath, code, gameName }: InviteLinkProps) {
  const url = inviteUrl(basePath, code)
  const [copied, setCopied] = useState(false)

  useEffect(() => {
    if (!copied) return
    const timer = setTimeout(() => setCopied(false), 2000)
    return () => clearTimeout(timer)
  }, [copied])

  const canShare = typeof navigator.share === 'function' && window.matchMedia('(pointer: coarse)').matches

  const share = async () => {
    if (canShare) {
      try {
        await navigator.share({ title: gameName, text: `Join my ${gameName} room`, url })
        return
      } catch (e) {
        // Closing the share sheet is not a failure; anything else falls back to copying.
        if (e instanceof DOMException && e.name === 'AbortError') return
      }
    }

    try {
      await navigator.clipboard.writeText(url)
      setCopied(true)
    } catch {
      // No clipboard (an insecure context, say): the link is on screen to copy by hand.
      window.prompt('Copy this link', url)
    }
  }

  return (
    <div className="invite-link">
      <button type="button" onClick={() => void share()}>
        {copied ? 'Link copied ✓' : canShare ? 'Share invite link' : 'Copy invite link'}
      </button>
      <span className="invite-url muted">{url.replace(/^https?:\/\//, '')}</span>
    </div>
  )
}
