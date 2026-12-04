import { describe, expect, it } from "vitest";

import { pastedFileName, renamePastedFile } from "@/features/notes/pasted-file-name";

const NOW = new Date(2026, 11, 3, 14, 5, 9);

const file = (name: string, type: string) => new File(["x"], name, { type });

describe("pastedFileName", () => {
  it("names a clipboard picture after the moment it was pasted", () => {
    expect(pastedFileName(file("image.png", "image/png"), NOW)).toBe(
      "Pasted image 2026-12-03 14-05-09.png",
    );
  });

  it("treats any clipboard extension and letter case the same way", () => {
    expect(pastedFileName(file("Image.JPEG", "image/jpeg"), NOW)).toBe(
      "Pasted image 2026-12-03 14-05-09.jpeg",
    );
  });

  it("keeps a real name", () => {
    expect(pastedFileName(file("Paris trip.jpg", "image/jpeg"), NOW)).toBe("Paris trip.jpg");
    expect(pastedFileName(file("image 2.png", "image/png"), NOW)).toBe("image 2.png");
  });

  it("takes the extension from the type when the file has no name", () => {
    expect(pastedFileName(file("", "image/svg+xml"), NOW)).toBe(
      "Pasted image 2026-12-03 14-05-09.svg",
    );
    expect(pastedFileName(file("", "application/pdf"), NOW)).toBe(
      "Pasted file 2026-12-03 14-05-09.pdf",
    );
    expect(pastedFileName(file("", ""), NOW)).toBe("Pasted file 2026-12-03 14-05-09");
  });
});

describe("renamePastedFile", () => {
  it("hands back the same file when the name stays", () => {
    const original = file("notes.pdf", "application/pdf");

    expect(renamePastedFile(original, NOW)).toBe(original);
  });

  it("keeps the bytes and type under the new name", async () => {
    const renamed = renamePastedFile(file("image.png", "image/png"), NOW);

    expect(renamed.name).toBe("Pasted image 2026-12-03 14-05-09.png");
    expect(renamed.type).toBe("image/png");
    expect(await renamed.text()).toBe("x");
  });
});
