import { HttpContextToken } from '@angular/common/http';

/**
 * Marks a request whose failure its caller shows in place (design: Angular "Refusal handling",
 * code audit T9.05 (R1-12, R2-2); LLD-H54 "SPA"). `CommandSubmission` and the read stores set it
 * on their requests; `problemInterceptor` then skips its global 500 snackbar for them, so each
 * failure is shown exactly once. The token is the only condition: no header is tested.
 *
 * It lives in its own file, next to `command-submission.ts` (which re-exports it), because the
 * interceptor reads it and `command-submission.ts` imports from the interceptor.
 */
export const ERRORS_SHOWN_IN_PLACE = new HttpContextToken<boolean>(() => false);
