/**
 * Splits on grapheme clusters, so a multi-codepoint emoji like ❤️ or 🤷‍♀️ counts and deletes as
 * one character rather than coming apart.
 */
export function graphemes(value: string): string[] {
  if (typeof Intl !== 'undefined' && 'Segmenter' in Intl) {
    const segmenter = new Intl.Segmenter(undefined, { granularity: 'grapheme' })
    return [...segmenter.segment(value)].map((s) => s.segment)
  }

  return [...value]
}
