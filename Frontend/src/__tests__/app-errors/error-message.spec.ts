import { describe, expect, it } from "vitest";

import { describeError } from "@/features/app-errors/error-message";

describe("describeError", () => {
  it.each([
    [
      'can\'t access property "length", $setup.modelCards is undefined',
      'Can\'t access property "length", $setup.modelCards is undefined',
    ],
    ["modelCards is not defined", "modelCards is not defined"],
    ["cards is not defined", "cards is not defined"],
    ["cards.map is not a function", "cards.map is not a function"],
    ["Cannot read properties of undefined", "Cannot read properties of undefined"],
  ])("presents %s", (message, expected) => {
    expect(describeError(new Error(message))).toBe(expected);
  });

  it("says so when there is nothing to show", () => {
    expect(describeError("boom")).toBe("No details were given.");
  });
});
