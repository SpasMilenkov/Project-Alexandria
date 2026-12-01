import { describe, expect, it } from "vitest";

import {
  caretBoxFrom,
  caretMove,
  glideDuration,
  sameCaretBox,
} from "@/features/notes/smooth-caret";

const line = (top: number, left = 40) => ({ height: 20, left, top });

describe("caretBoxFrom", () => {
  it("places the caret relative to the box it is drawn in", () => {
    expect(caretBoxFrom({ bottom: 230, left: 140, top: 210 }, { left: 100, top: 50 })).toEqual({
      height: 20,
      left: 40,
      top: 160,
    });
  });
});

describe("sameCaretBox", () => {
  it("matches only a caret already at the same place and height", () => {
    expect(sameCaretBox(null, line(100))).toBe(false);
    expect(sameCaretBox(line(100), line(100))).toBe(true);
    expect(sameCaretBox(line(100), line(100, 48))).toBe(false);
    expect(sameCaretBox(line(100), { height: 36, left: 40, top: 100 })).toBe(false);
  });
});

describe("caretMove", () => {
  it("jumps when there is no caret on screen yet", () => {
    expect(caretMove(null, line(100))).toBe("jump");
  });

  it("glides along a line, either way", () => {
    expect(caretMove(line(100, 40), line(100, 48))).toBe("glide");
    expect(caretMove(line(100, 400), line(100, 0))).toBe("glide");
  });

  it("swoops to the line just below or above, a new paragraph's included", () => {
    expect(caretMove(line(100, 900), line(128, 0))).toBe("swoop");
    expect(caretMove(line(100, 900), line(144, 0))).toBe("swoop");
    expect(caretMove(line(128, 0), line(100, 900))).toBe("swoop");
  });

  it("jumps anywhere farther", () => {
    expect(caretMove(line(100), line(400))).toBe("jump");
  });
});

describe("glideDuration", () => {
  it("follows the typing rhythm within its bounds", () => {
    expect(glideDuration(70)).toBe(70);
    expect(glideDuration(20)).toBe(45);
    expect(glideDuration(150)).toBe(90);
  });

  it("uses the default for a lone keystroke", () => {
    expect(glideDuration(null)).toBe(75);
    expect(glideDuration(5000)).toBe(75);
  });
});
