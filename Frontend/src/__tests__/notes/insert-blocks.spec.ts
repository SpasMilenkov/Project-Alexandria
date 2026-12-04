import { describe, expect, it } from "vitest";

import { insertBlocksAt } from "@/features/notes/insert-blocks";

const EMBED = "![](alexandria://file/a)";

describe("insertBlocksAt", () => {
  it("fills an empty note", () => {
    expect(insertBlocksAt("", 0, [EMBED])).toEqual({ caret: EMBED.length, text: EMBED });
  });

  it("splits the line the caret is in", () => {
    const { text } = insertBlocksAt("before after", 7, [EMBED]);

    expect(text).toBe(`before \n\n${EMBED}\n\nafter`);
  });

  it("adds only the line breaks that are missing", () => {
    expect(insertBlocksAt("one\n\ntwo", 5, [EMBED]).text).toBe(`one\n\n${EMBED}\n\ntwo`);
    expect(insertBlocksAt("one\n", 4, [EMBED]).text).toBe(`one\n\n${EMBED}`);
  });

  it("gives each block its own paragraph and leaves the caret after the last", () => {
    const second = "![](alexandria://file/b)";
    const { caret, text } = insertBlocksAt("end", 3, [EMBED, second]);

    expect(text).toBe(`end\n\n${EMBED}\n\n${second}`);
    expect(caret).toBe(text.length);
  });

  it("changes nothing when there is nothing to insert", () => {
    expect(insertBlocksAt("text", 2, [])).toEqual({ caret: 2, text: "text" });
  });
});
