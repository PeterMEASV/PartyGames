import { graphemes } from '../../../shared/graphemes.ts'
import type { AnswerFormat } from './types.ts'

/** Whether what they have entered is a complete answer for the shape the prompt asked for. */
export function isComplete(format: AnswerFormat, emojiCount: number, value: string): boolean {
  if (format === 'Emoji') {
    return graphemes(value).length === emojiCount
  }

  return value.trim().length > 0
}
