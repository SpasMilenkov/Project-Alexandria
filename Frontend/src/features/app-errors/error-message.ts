// Firefox messages start in lowercase ("can't access property ..."). A message that opens with
// the name of a variable ("modelCards is undefined") keeps it, since its casing is part of the
// clue.
const OPENS_WITH_PLAIN_WORD = /^[a-z]+(?:'[a-z]+)? (?!is )/u;

const sentenceCase = (message: string): string => {
  if (!OPENS_WITH_PLAIN_WORD.test(message)) return message;

  return message.charAt(0).toUpperCase() + message.slice(1);
};

export const describeError = (error: unknown): string => {
  if (error instanceof Error && error.message) return sentenceCase(error.message);

  return "No details were given.";
};
