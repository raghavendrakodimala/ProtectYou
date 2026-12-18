import { execFileSync } from 'node:child_process';
import { join } from 'node:path';

/**
 * Runs once before the web server starts: `reseed` the Demo database (Security Q-02).
 * Specs are therefore repeatable; a spec that changes data must not rely on state another spec leaves.
 */
export default function globalSetup(): void {
  execFileSync(
    'dotnet',
    ['run', '--project', join(__dirname, '../../src/backend/ProtectYou.Api'), '-c', 'Release', '--no-build', '--no-launch-profile', '--', 'reseed'],
    { env: { ...process.env, ASPNETCORE_ENVIRONMENT: 'Demo' }, stdio: 'inherit' },
  );
}
