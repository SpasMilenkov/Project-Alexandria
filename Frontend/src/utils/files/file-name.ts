// Extension parsing shared by explorer rows and rename flows. Leading-dot
// files (.gitignore, .env) and extensionless names yield an empty string.
export const getFileExtension = (fileName: string): string => {
  const lastDot = fileName.lastIndexOf(".");
  if (lastDot <= 0 || lastDot === fileName.length - 1) {
    return "";
  }
  return fileName.slice(lastDot + 1);
};

// Splits a name that is too long for one line at the last space, dash or underscore that fits.
// The first part is empty when the name fits as it is or has no such place to break.
export const splitNameLines = (
  name: string,
  fits: (text: string) => boolean,
): { first: string; rest: string } => {
  if (fits(name)) return { first: "", rest: name };

  let first = "";

  for (const { index } of name.matchAll(/[ _-]/gu)) {
    const head = name.slice(0, index + 1);

    if (!fits(head.trimEnd())) break;

    first = head;
  }

  const rest = name.slice(first.length).trimStart();

  if (!first.trim() || !rest) return { first: "", rest: name };

  return { first: first.trimEnd(), rest };
};

// Shortens a name in the middle until it fits, like Finder does: the start and the end stay, and
// so does the extension unless there is no room for anything else.
export const truncateMiddle = (
  name: string,
  fits: (text: string) => boolean,
  keepExtension = true,
): string => {
  if (fits(name)) return name;

  const characters = Array.from(name);
  const extension = keepExtension ? getFileExtension(name) : "";
  // The dot, plus one letter before it: an ellipsis right next to the dot reads as four dots.
  const extensionLength = extension ? Array.from(extension).length + 2 : 0;

  const shortened = (kept: number) => {
    const tail = Math.min(kept - 1, Math.max(extensionLength, Math.floor(kept / 2)));
    const start = characters.slice(0, kept - tail).join("");
    const end = characters.slice(characters.length - tail).join("");

    return `${start.trimEnd()}…${tail > 0 ? end.trimStart() : ""}`;
  };

  let low = 1;
  let high = characters.length - 1;

  while (low < high) {
    const middle = Math.ceil((low + high) / 2);

    if (fits(shortened(middle))) low = middle;
    else high = middle - 1;
  }

  return shortened(low);
};
