import { HttpErrorResponse } from '@angular/common/http';

/** RFC 9457 Problem Details as returned by the API. `code` is stable; branch on it, not on text. */
export interface Problem {
  status: number;
  title?: string;
  detail?: string;
  code?: string;
}

/** The stable error code of an API problem response (e.g. 'Catalog.Product.Sku.Taken'), if there is one. */
export function problemCode(error: unknown): string | null {
  if (error instanceof HttpErrorResponse) {
    return (error.error as Partial<Problem> | null)?.code ?? null;
  }
  return null;
}

/** A user-facing message for any error thrown by HttpClient. */
export function problemMessage(error: unknown): string {
  if (error instanceof HttpErrorResponse) {
    if (error.status === 0) {
      return 'The server is not reachable. Check your connection and try again.';
    }
    if (error.status === 429) {
      return 'Too many attempts. Please wait a minute and try again.';
    }
    const problem = error.error as Partial<Problem> | null;
    if (problem?.detail) {
      return problem.detail;
    }
    if (problem?.title) {
      return problem.title;
    }
  }
  return 'Something went wrong. Please try again.';
}
