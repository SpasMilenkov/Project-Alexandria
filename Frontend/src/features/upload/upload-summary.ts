import { formatCount, formatNumber, pluralize } from "@/utils/count";

export interface FolderUploadResult {
  /** The folder it went into, as the person saw it named. */
  destination: string;
  /** Files left out because the destination has them encrypted, and this upload wouldn't be. */
  encrypted: number;
  /** What was uploaded, such as a folder's name in quotes. */
  subject: string;
  /** Files left out because the destination already had them with the same content. */
  unchanged: number;
  uploaded: number;
}

/** The title and description for a folder upload in which no file failed. */
export const describeFolderUpload = ({
  destination,
  encrypted,
  subject,
  unchanged,
  uploaded,
}: FolderUploadResult): { description: string; title: string } => {
  const parts: string[] = [];
  let title = `Uploaded ${subject}`;

  if (uploaded > 0 || unchanged + encrypted === 0) {
    parts.push(`${formatCount(uploaded, "file")} uploaded to ${destination}`);
  } else if (encrypted > 0) {
    title = `Nothing uploaded from ${subject}`;
  } else {
    title = `Nothing new to upload from ${subject}`;
  }

  if (unchanged > 0) {
    const files = parts.length > 0 ? formatNumber(unchanged) : formatCount(unchanged, "file");
    parts.push(`${files} ${pluralize(unchanged, "was", "were")} already there`);
  }

  if (encrypted > 0) {
    const leftAlone = pluralize(encrypted, "was left as it is", "were left as they are");
    parts.push(`${formatCount(encrypted, "encrypted file")} ${leftAlone}`);
  }

  return { description: parts.join(", "), title };
};
