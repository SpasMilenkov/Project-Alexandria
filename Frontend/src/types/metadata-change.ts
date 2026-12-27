import type { MediaFileDto } from "@/api/streaming";

// The details one edit saved, and the files that took it.
export interface MetadataChange {
  fileIds: string[];
  patch: Partial<Pick<MediaFileDto, "album" | "artist" | "title">>;
}
