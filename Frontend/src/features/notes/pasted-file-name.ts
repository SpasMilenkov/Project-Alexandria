import { padTwoDigits } from "@/utils/count";

// Browsers call every image taken from the clipboard "image.png" (or another extension), which
// says nothing about it. A copied file that really is called that gets a new name too.
const CLIPBOARD_NAME = /^image\.[a-z0-9]+$/iu;

// Hyphens instead of colons, which some file systems refuse in a name.
const stamp = (now: Date) => {
  const date = `${now.getFullYear()}-${padTwoDigits(now.getMonth() + 1)}-${padTwoDigits(now.getDate())}`;
  const time = `${padTwoDigits(now.getHours())}-${padTwoDigits(now.getMinutes())}-${padTwoDigits(now.getSeconds())}`;

  return `${date} ${time}`;
};

const extensionOf = (file: File) => {
  const dot = file.name.lastIndexOf(".");

  if (dot > 0) return file.name.slice(dot).toLowerCase();

  // "image/svg+xml" names the format before the plus.
  const subtype = file.type.split("/")[1]?.split("+")[0];

  if (subtype) return `.${subtype}`;

  return "";
};

/** The name a pasted file is saved under: its own, unless the clipboard gave it none worth keeping. */
export const pastedFileName = (file: File, now: Date): string => {
  const name = file.name.trim();

  if (name && !CLIPBOARD_NAME.test(name)) return name;

  const noun = file.type.startsWith("image/") ? "image" : "file";

  return `Pasted ${noun} ${stamp(now)}${extensionOf(file)}`;
};

/** The pasted file under the name from {@link pastedFileName}; the same file when that changes nothing. */
export const renamePastedFile = (file: File, now: Date): File => {
  const name = pastedFileName(file, now);

  if (name === file.name) return file;

  return new File([file], name, { lastModified: file.lastModified, type: file.type });
};
