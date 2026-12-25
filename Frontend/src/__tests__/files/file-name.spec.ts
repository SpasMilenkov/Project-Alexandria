import { describe, expect, it } from "vitest";

import { splitNameLines, truncateMiddle } from "@/utils/files/file-name";

const upTo = (length: number) => (text: string) => text.length <= length;

describe("splitNameLines", () => {
  it("keeps a name that fits on one line", () => {
    expect(splitNameLines("Photos", upTo(10))).toEqual({ first: "", rest: "Photos" });
  });

  it("fills the first line and breaks between words", () => {
    expect(splitNameLines("Household bills and receipts", upTo(16))).toEqual({
      first: "Household bills",
      rest: "and receipts",
    });
  });

  it("breaks after dashes and underscores without losing them", () => {
    expect(splitNameLines("scan_2026-11-04.pdf", upTo(10))).toEqual({
      first: "scan_2026-",
      rest: "11-04.pdf",
    });
  });

  it("never splits a single long word or an extension", () => {
    const name = "screenshotofthedashboard.png";

    expect(splitNameLines(name, upTo(10))).toEqual({ first: "", rest: name });
  });
});

describe("truncateMiddle", () => {
  it("leaves a name alone when it fits", () => {
    expect(truncateMiddle("CV", upTo(2))).toBe("CV");
  });

  it("uses the full width and keeps the extension", () => {
    expect(truncateMiddle("Quarterly report final.pdf", upTo(12))).toBe("Quarte…l.pdf");
    expect(truncateMiddle("holiday.jpeg", upTo(8))).toBe("h…y.jpeg");
  });

  it("leaves no space next to the ellipsis", () => {
    expect(truncateMiddle("Projects 2026", upTo(10), false)).toBe("Proje…2026");
  });

  it("treats a dot in a folder name as text", () => {
    expect(truncateMiddle("v1.archive-of-everything", upTo(9), false)).toBe("v1.a…hing");
  });

  it("still returns something when nothing fits", () => {
    expect(truncateMiddle("photo.jpeg", () => false)).toBe("p…");
  });
});
