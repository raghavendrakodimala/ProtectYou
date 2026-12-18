/**
 * Minimal ambient Node declarations for the e2e harness only. `@types/node` is not an approved
 * dependency (design.md "Front end (dev)" names only Playwright and axe), so the few Node APIs
 * the harness uses are declared here.
 */
declare const process: { env: Record<string, string | undefined> };
declare const __dirname: string;
declare module 'node:fs' {
  export function readFileSync(path: string, encoding: 'utf8'): string;
}
declare module 'node:path' {
  export function join(...parts: string[]): string;
}
declare module 'node:child_process' {
  export function execFileSync(
    file: string,
    args: readonly string[],
    options?: { env?: Record<string, string | undefined>; stdio?: 'inherit' },
  ): void;
}
/** Minimal `Buffer`: only what the specs use to build upload payloads (`Buffer.from`, `alloc`, `copy`). */
interface Buffer extends Uint8Array {
  copy(target: Uint8Array): number;
}
declare const Buffer: {
  from(data: string | readonly number[]): Buffer;
  alloc(size: number): Buffer;
};
