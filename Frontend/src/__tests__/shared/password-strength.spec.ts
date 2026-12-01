import { describe, expect, it } from "vitest";

import {
  ENCRYPTION_MIN_SCORE,
  getPasswordRequirements,
  loadPasswordEstimator,
  meetsPasswordRequirements,
  personalPasswordWords,
} from "@/features/password/strength";

describe("password requirements", () => {
  it("uses the length each caller asks for", () => {
    const password = "Abcdef1!x";

    expect(meetsPasswordRequirements(password, 8)).toBe(true);
    expect(meetsPasswordRequirements(password, 16)).toBe(false);
    expect(getPasswordRequirements(password, 16)[0]).toEqual({
      label: "At least 16 characters",
      met: false,
    });
  });
});

describe("personal password words", () => {
  it("adds the email's local part and skips missing values", () => {
    expect(personalPasswordWords("jane.smith", "jane@example.com", undefined)).toEqual([
      "alexandria",
      "jane.smith",
      "jane@example.com",
      "jane",
    ]);
  });
});

describe("password estimator", () => {
  it.each(["Password123!", "StrongPassword123!", "Tr0ub4dor&3"])(
    "keeps %s below Good although it passes every rule",
    async (password) => {
      const estimator = await loadPasswordEstimator();

      expect(meetsPasswordRequirements(password, 8)).toBe(true);
      expect(estimator.check(password, []).score).toBeLessThan(ENCRYPTION_MIN_SCORE);
    },
  );

  it("rates a long unrelated passphrase as strong", async () => {
    const estimator = await loadPasswordEstimator();

    expect(estimator.check("Copper-Lantern-91-Quietly-Orbit", []).score).toBe(4);
  });

  it("scores a password built from the account's name lower once the name is known", async () => {
    const estimator = await loadPasswordEstimator();
    const password = "Vrelinsky2024!";

    const unknown = estimator.check(password, []).guessesLog10;
    const known = estimator.check(password, personalPasswordWords("vrelinsky")).guessesLog10;

    expect(known).toBeLessThan(unknown);
  });

  it("reuses one estimator across screens", async () => {
    expect(await loadPasswordEstimator()).toBe(await loadPasswordEstimator());
  });
});
