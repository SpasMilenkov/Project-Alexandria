import { describe, expect, it } from "vitest";

import { clipboardFiles } from "@/features/notes/clipboard-files";

const clipboard = (files: File[], html = "") =>
  ({
    files,
    getData: (type: string) => (type === "text/html" ? html : ""),
  }) as unknown as DataTransfer;

const picture = new File(["x"], "image.png", { type: "image/png" });

describe("clipboardFiles", () => {
  it("uploads a screenshot", () => {
    expect(clipboardFiles(clipboard([picture]))).toEqual([picture]);
  });

  it("uploads a picture copied from a web page, whose HTML is only the picture", () => {
    expect(
      clipboardFiles(
        clipboard([picture], '<meta charset="utf-8"><img src="https://example.test/a.png">'),
      ),
    ).toEqual([picture]);
  });

  it("pastes copied cells as text, not as the picture of them", () => {
    expect(clipboardFiles(clipboard([picture], "<table><tr><td>Total</td></tr></table>"))).toEqual(
      [],
    );
  });

  it("finds nothing in a text paste or an empty clipboard", () => {
    expect(clipboardFiles(clipboard([], "<p>Hello</p>"))).toEqual([]);
    expect(clipboardFiles(null)).toEqual([]);
  });
});
