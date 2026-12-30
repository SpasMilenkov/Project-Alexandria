import { describe, expect, it } from "vitest";

import { describeFolderUpload } from "@/features/upload/upload-summary";

const describeCounts = (uploaded: number, unchanged: number, encrypted = 0) =>
  describeFolderUpload({ destination: "Home", encrypted, subject: '"Trip"', unchanged, uploaded });

describe("describeFolderUpload", () => {
  it("counts the uploaded files", () => {
    expect(describeCounts(40, 0)).toEqual({
      description: "40 files uploaded to Home",
      title: 'Uploaded "Trip"',
    });
  });

  it("says how many files were already there", () => {
    expect(describeCounts(40, 60).description).toBe(
      "40 files uploaded to Home, 60 were already there",
    );
    expect(describeCounts(1, 1).description).toBe("1 file uploaded to Home, 1 was already there");
  });

  it("says how many encrypted files were left alone", () => {
    expect(describeCounts(40, 0, 1).description).toBe(
      "40 files uploaded to Home, 1 encrypted file was left as it is",
    );
    expect(describeCounts(40, 60, 2).description).toBe(
      "40 files uploaded to Home, 60 were already there, 2 encrypted files were left as they are",
    );
  });

  it("doesn't claim an upload when every file was already there", () => {
    expect(describeCounts(0, 60)).toEqual({
      description: "60 files were already there",
      title: 'Nothing new to upload from "Trip"',
    });
  });

  it("doesn't call an encrypted file unchanged when nothing was uploaded", () => {
    expect(describeCounts(0, 60, 1)).toEqual({
      description: "60 files were already there, 1 encrypted file was left as it is",
      title: 'Nothing uploaded from "Trip"',
    });
  });
});
