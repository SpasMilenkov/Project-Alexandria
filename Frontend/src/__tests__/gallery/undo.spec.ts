import { describe, expect, it } from "vitest";

import type { GalleryPhoto } from "@/api/gallery";

import { describeUndo } from "@/features/gallery/undo";

const photo = (id: string) => ({ fileId: id, name: `${id}.jpg` }) as GalleryPhoto;

const back = (id: string, name = `${id}.jpg`) => ({ id, isDirectory: false, location: [], name });

describe("describeUndo", () => {
  it("names a photo that came back, and its new name when the old one was taken", () => {
    expect(describeUndo([photo("a")], [back("a")]).success?.title).toBe('Restored "a.jpg"');
    expect(describeUndo([photo("a")], [back("a", "a (2).jpg")]).success?.title).toBe(
      'Restored "a.jpg" as "a (2).jpg"',
    );
  });

  it("counts several photos and those that were renamed", () => {
    const { missing, success } = describeUndo(
      [photo("a"), photo("b")],
      [back("a"), back("b", "b (2).jpg")],
    );

    expect(success).toEqual({
      description: "1 item was renamed because its name is already in use.",
      title: "Restored 2 photos",
    });
    expect(missing).toEqual([]);
  });

  it("keeps apart what didn't come back", () => {
    const some = describeUndo([photo("a"), photo("b")], [back("a")]);
    expect(some.success?.title).toBe('Restored "a.jpg"');
    expect(some.missing).toEqual([photo("b")]);

    expect(describeUndo([photo("a")], [])).toEqual({ missing: [photo("a")], success: null });
  });
});
