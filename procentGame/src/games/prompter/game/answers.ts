/**
 * What counts as a word in an answer. Mirrors server/DataAccess/Games/Prompter/PrompterAnswers.cs
 * exactly — the server has the final say, so if the two ever disagree the player sees a counter
 * that lies. Keep them in step.
 *
 * Punctuation joins count as breaks (zebra-steak is two words), three or more CamelCase humps
 * count separately (ZebraSteakFries is three, SpongeBob is one), and no single word may run past
 * the room's maxWordLength — which is what stops zebrasteakwithfries.
 */

const SEPARATORS = /[\s\-_/\\.,;:+&|~*]+/
const CAMEL_SEAM = /(?<=\p{Ll})(?=\p{Lu})/u

export function tokens(answer: string): string[] {
  return answer.split(SEPARATORS).filter((t) => t.length > 0)
}

export function wordCount(answer: string): number {
  return tokens(answer).reduce((sum, token) => {
    const humps = token.split(CAMEL_SEAM).length
    return sum + (humps >= 3 ? humps : 1)
  }, 0)
}

export function longestWord(answer: string): number {
  return tokens(answer).reduce((longest, t) => Math.max(longest, t.length), 0)
}
