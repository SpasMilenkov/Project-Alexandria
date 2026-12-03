// HTML with nothing to read: what a browser's "Copy image" puts beside the picture itself.
const isOnlyPictures = (html: string) => {
  const body = new DOMParser().parseFromString(html, "text/html").body;

  return (body.textContent ?? "").trim() === "";
};

/**
 * The files a paste should upload, or none when it should paste as text. Spreadsheets and word
 * processors put a picture of the copied cells or page beside its HTML; that paste is the text.
 * A screenshot, a copied file, or a picture copied from a web page uploads.
 */
export const clipboardFiles = (data: DataTransfer | null): File[] => {
  const files = [...(data?.files ?? [])];

  if (files.length === 0) return [];

  const html = data?.getData("text/html") ?? "";

  if (html && !isOnlyPictures(html)) return [];

  return files;
};
