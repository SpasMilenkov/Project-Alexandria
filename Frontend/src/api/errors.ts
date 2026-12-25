export type ApiErrorKind = "http" | "network" | "timeout";

interface ApiErrorDetails<T> {
  cause?: unknown;
  data?: T;
  kind: ApiErrorKind;
  status?: number;
}

export class ApiError<T = unknown> extends Error {
  readonly data?: T;

  readonly kind: ApiErrorKind;

  readonly status?: number;

  constructor(message: string, { cause, data, kind, status }: ApiErrorDetails<T>) {
    super(message, { cause });

    this.name = "ApiError";
    this.data = data;
    this.kind = kind;
    this.status = status;
  }
}

export const isApiError = (err: unknown): err is ApiError => err instanceof ApiError;

/** The response status, or null when the request never got one. */
export const httpStatus = (err: unknown): number | null => {
  if (!isApiError(err)) return null;

  return err.status ?? null;
};

/** Session refreshes cause short-lived 401s and 403s, so panels keep waiting instead of showing them. */
export const isAuthError = (err: unknown): boolean => {
  const status = httpStatus(err);

  return status === 401 || status === 403;
};
