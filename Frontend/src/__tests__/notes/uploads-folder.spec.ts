import { describe, expect, it } from "vitest";

import { isDefaultUploadsFolder } from "@/features/notes/uploads-folder";

const NOTES = { id: "notes", name: "Notes" };

describe("isDefaultUploadsFolder", () => {
  it("treats an unset folder as the default", () => {
    expect(isDefaultUploadsFolder(null, [], NOTES.id)).toBe(true);
  });

  it("recognises the folder the server made, counted up or not", () => {
    const made = { id: "a", name: "Attachments" };
    const counted = { id: "b", name: "Attachments 2" };

    expect(isDefaultUploadsFolder("a", [NOTES, made], NOTES.id)).toBe(true);
    expect(isDefaultUploadsFolder("b", [NOTES, counted], NOTES.id)).toBe(true);
  });

  it("counts a folder picked elsewhere as a change", () => {
    const photos = { id: "p", name: "Photos" };
    const elsewhere = { id: "x", name: "Attachments" };

    expect(isDefaultUploadsFolder("p", [NOTES, photos], NOTES.id)).toBe(false);
    expect(isDefaultUploadsFolder("x", [{ id: "work", name: "Work" }, elsewhere], NOTES.id)).toBe(
      false,
    );
  });

  it("doesn't judge by a path that belongs to another folder", () => {
    expect(
      isDefaultUploadsFolder("new", [NOTES, { id: "old", name: "Attachments" }], NOTES.id),
    ).toBe(false);
  });
});
