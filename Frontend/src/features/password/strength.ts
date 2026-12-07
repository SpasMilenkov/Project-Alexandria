import type { ZxcvbnFactory } from "@zxcvbn-ts/core";

export const ACCOUNT_PASSWORD_MIN_LENGTH = 8;
export const ACCOUNT_PASSWORD_MAX_LENGTH = 100;
export const ENCRYPTION_PASSWORD_MIN_LENGTH = 16;

// The encryption key is derived from this password in the browser, so a stolen file can be
// attacked offline at full speed and nothing on the server stops a weak choice.
export const ENCRYPTION_MIN_SCORE = 3;

// Indexed by the estimator's score, 0 (guessable in a few tries) to 4 (very hard to guess).
export const PASSWORD_STRENGTH_LEVELS = [
  { barColor: "bg-red-400", label: "Very weak", textColor: "text-red-500" },
  { barColor: "bg-orange-400", label: "Weak", textColor: "text-orange-500" },
  { barColor: "bg-yellow-400", label: "Fair", textColor: "text-yellow-600 dark:text-yellow-400" },
  { barColor: "bg-lime-400", label: "Good", textColor: "text-lime-600 dark:text-lime-400" },
  { barColor: "bg-green-500", label: "Strong", textColor: "text-green-600 dark:text-green-400" },
] as const;

export type PasswordStrengthLevel = (typeof PASSWORD_STRENGTH_LEVELS)[number];

export const STRENGTH_IDLE_TEXT = "text-gray-600 dark:text-gray-400";
export const STRENGTH_IDLE_BAR = "bg-gray-200 dark:bg-gray-700";

export interface PasswordRequirement {
  label: string;
  met: boolean;
}

export const getPasswordRequirements = (
  password: string,
  minLength: number,
): PasswordRequirement[] => [
  { label: `At least ${minLength} characters`, met: password.length >= minLength },
  { label: "One uppercase letter", met: /[A-Z]/u.test(password) },
  { label: "One lowercase letter", met: /[a-z]/u.test(password) },
  { label: "One number", met: /[0-9]/u.test(password) },
  { label: "One special character", met: /[^a-zA-Z0-9]/u.test(password) },
];

export const meetsPasswordRequirements = (password: string, minLength: number) =>
  getPasswordRequirements(password, minLength).every((requirement) => requirement.met);

// Words an attacker who knows the person or the app would try first.
export const personalPasswordWords = (...values: (string | null | undefined)[]) => {
  const words = ["alexandria"];

  for (const value of values.filter((entry): entry is string => Boolean(entry))) {
    words.push(value);

    const [localPart] = value.split("@");
    if (localPart && localPart !== value) words.push(localPart);
  }

  return words;
};

// The library's own thresholds aim at online guessing and call 10^8 guesses "Good", which put
// "StrongPassword123!" one step from the top. Account hashes use slow PBKDF2 and the encryption
// key slow Argon2id; against either, an attacker with a stolen copy manages about 10^4 guesses a
// second at most, so the bands below mean: minutes, about a day, months, decades.
const SCORE_THRESHOLDS = { 0: 1e6, 1: 1e9, 2: 1e11, 3: 1e13 };

// Unchanged library defaults; the option only accepts both halves together.
const ATTACK_SPEEDS = {
  offlineFastHashingXPerSecond: 1e10,
  offlineSlowHashingXPerSecond: 1e4,
  onlineNoThrottlingXPerSecond: 10,
  onlineThrottlingXPerHour: 100,
};

let estimatorLoad: Promise<ZxcvbnFactory> | null = null;

const createEstimator = async () => {
  // The dictionaries are a few megabytes, so they load only when a password screen asks.
  const [{ ZxcvbnFactory }, common, english] = await Promise.all([
    import("@zxcvbn-ts/core"),
    import("@zxcvbn-ts/language-common"),
    import("@zxcvbn-ts/language-en"),
  ]);

  return new ZxcvbnFactory({
    dictionary: { ...common.dictionary, ...english.dictionary },
    graphs: common.adjacencyGraphs,
    timeEstimationValues: { attackTime: ATTACK_SPEEDS, scoring: SCORE_THRESHOLDS },
    translations: english.translations,
    useLevenshteinDistance: true,
  });
};

export const loadPasswordEstimator = () => {
  estimatorLoad ??= createEstimator().catch((err: unknown) => {
    // A failed chunk load is often a network blip, so the next screen gets a fresh try.
    estimatorLoad = null;
    throw err;
  });

  return estimatorLoad;
};
