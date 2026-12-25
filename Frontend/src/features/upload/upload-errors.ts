import { UploadItemError } from "./upload-batches";

const HTTP_ERROR_MAP: Record<number, string> = {
  400: "The request was invalid. Check your file and try again.",
  401: "Your session expired. Please reload and log back in.",
  403: "You don't have permission to upload here.",
  404: "The upload destination was not found.",
  409: "A file with this name already exists in this directory.",
  413: "The file is too large to upload to this server.",
  422: "The file could not be processed. It may be corrupted.",
  429: "Too many uploads at once. Wait a moment and retry.",
  500: "Something went wrong on the server. Try again in a moment.",
  502: "The server is temporarily unreachable. Try again shortly.",
  503: "The service is currently unavailable. Try again shortly.",
};

export const extractErrorMessage = (err: any): string => {
  if (err instanceof DOMException && err.name === "AbortError") return "Cancelled";

  if (err instanceof UploadItemError) return err.message;

  if (err instanceof DOMException || err?.name === "OperationError")
    return "Encryption failed. Check your password and try again.";

  if (err?.status === undefined)
    return "Could not reach the server. Check your connection and try again.";

  const status: number | undefined = err?.status;
  if (status && HTTP_ERROR_MAP[status]) return HTTP_ERROR_MAP[status];
  if (status && status >= 500) return "Something went wrong on the server. Try again in a moment.";

  const data = err?.data;
  if (data?.errors && typeof data.errors === "object") {
    const messages = Object.values(data.errors as Record<string, string[]>)
      .flat()
      .filter(Boolean);
    if (messages.length) return messages.join(" · ");
  }
  if (data?.message && data.message.length < 120) return data.message;

  return "An unexpected error occurred. Please try again.";
};
