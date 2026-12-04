import { shallowReactive } from "vue";

// Formats every browser can draw in an <img>. Others (HEIC, TIFF) wait for the server's preview.
const DRAWABLE_TYPES = new Set([
  "image/apng",
  "image/avif",
  "image/gif",
  "image/jpeg",
  "image/png",
  "image/svg+xml",
  "image/webp",
]);

// Pictures uploaded from this tab, keyed by file ID, so an embed can show one straight away
// instead of waiting for the server to render its preview.
const urls = shallowReactive(new Map<string, string>());

export const rememberLocalPreview = (fileId: string, file: Blob) => {
  if (!DRAWABLE_TYPES.has(file.type)) return;

  const previous = urls.get(fileId);

  if (previous) URL.revokeObjectURL(previous);

  urls.set(fileId, URL.createObjectURL(file));
};

export const localPreviewUrl = (fileId: string): string | null => urls.get(fileId) ?? null;

/** Frees every remembered picture; called when the editor that uploaded them closes. */
export const releaseLocalPreviews = () => {
  for (const url of urls.values()) URL.revokeObjectURL(url);

  urls.clear();
};
