import { httpStatus } from "@/api/errors";

export const QUERY_RETRIES = 3;

// An expired session, a timeout and a rate limit can all clear up by the next try.
const TEMPORARY_STATUSES = new Set([401, 408, 429]);

/**
 * Whether a failed query is worth sending again. Other 4xx answers, such as a deleted file or
 * missing access, stay the same, and retrying them only delays the error on screen.
 */
export const shouldRetryQuery = (failureCount: number, error: unknown): boolean => {
  if (failureCount >= QUERY_RETRIES) return false;

  const status = httpStatus(error);

  if (status === null || status >= 500) return true;

  return TEMPORARY_STATUSES.has(status);
};
