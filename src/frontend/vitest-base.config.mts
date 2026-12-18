import { defineConfig } from 'vitest/config';

// Gate stability ruling (design.md, T9.14b): the per-test and per-hook limits are raised globally,
// never per spec, so a first render under machine load does not time out at the 5000 ms default.
export default defineConfig({
  test: {
    testTimeout: 15000,
    hookTimeout: 15000,
  },
});
