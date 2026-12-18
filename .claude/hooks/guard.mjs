// PreToolUse guard for the project's hard rules (.claude/rules/sdd-workflow.md and the security constraints).
// Reads the hook payload on stdin. Exit code 2 blocks the tool call and shows stderr to Claude; exit 0 allows it.
//
// Blocks:
//   1. Force pushes (git push --force, -f, --force-with-lease, +refspec).
//   2. New dependencies outside design.md: dotnet add package, npm install/i/add <package>.
//      (npm ci and a bare npm install that only restores the lock file stay allowed.)
//   3. A real password written into appsettings*.json, launchSettings.json or a .env file.
//      Secrets belong in user-secrets or pgpass, never in tracked configuration.

import { readFileSync } from 'node:fs';
import { basename } from 'node:path';

const block = (reason) => {
  process.stderr.write(`Blocked by .claude/hooks/guard.mjs: ${reason}\n`);
  process.exit(2);
};

let payload;
try {
  payload = JSON.parse(readFileSync(0, 'utf8'));
} catch {
  process.exit(0); // Not a payload we understand: do not get in the way.
}

const tool = payload.tool_name ?? '';
const input = payload.tool_input ?? {};

if (tool === 'Bash' || tool === 'PowerShell') {
  const command = String(input.command ?? '');
  // Check each simple command of a chain separately.
  for (const part of command.split(/&&|\|\||;|\||\n/)) {
    const tokens = part.trim().split(/\s+/).filter(Boolean);
    if (tokens.length === 0) continue;

    const gitPush = tokens.indexOf('push');
    if (tokens.includes('git') && gitPush > tokens.indexOf('git')) {
      const args = tokens.slice(gitPush + 1);
      if (args.some((a) => a === '-f' || a.startsWith('--force') || /^-[a-zA-Z]*f[a-zA-Z]*$/.test(a) || a.startsWith('+'))) {
        block('force pushes are not allowed. Make a normal commit and push.');
      }
    }

    const dotnet = tokens.indexOf('dotnet');
    if (dotnet >= 0 && tokens[dotnet + 1] === 'add' && tokens.slice(dotnet + 2).includes('package')) {
      block('adding a NuGet package needs it in the approved design.md first (sdd-workflow.md, No Unapproved Scope). Escalate to the lead-engineer.');
    }

    const npm = tokens.indexOf('npm');
    if (npm >= 0 && ['install', 'i', 'add', 'in', 'isntall'].includes(tokens[npm + 1])) {
      const rest = tokens.slice(npm + 2);
      const packages = [];
      for (let i = 0; i < rest.length; i++) {
        const t = rest[i];
        if (t === '--prefix' || t === '-C' || t === '--workspace' || t === '-w') { i++; continue; }
        if (t.startsWith('-')) continue;
        if (/^[<>2]/.test(t)) break; // redirection
        packages.push(t);
      }
      if (packages.length > 0) {
        block(`installing npm packages (${packages.join(', ')}) needs them in the approved design.md first (sdd-workflow.md, No Unapproved Scope). Use npm ci to restore.`);
      }
    }
  }
}

if (tool === 'Write' || tool === 'Edit' || tool === 'MultiEdit') {
  const file = basename(String(input.file_path ?? '')).toLowerCase();
  const isConfig = /^appsettings.*\.json$/.test(file) || file === 'launchsettings.json' || file === '.env' || file.startsWith('.env.');
  if (isConfig) {
    const texts = [input.content, input.new_string, ...(input.edits ?? []).map((e) => e.new_string)].filter(Boolean).map(String);
    for (const text of texts) {
      if (/password\s*=\s*[^;"'\s]/i.test(text) || /"[^"]*password[^"]*"\s*:\s*"[^"]+"/i.test(text)) {
        block(`a password value in ${file}. Keep secrets in dotnet user-secrets (or pgpass); leave the setting empty in tracked files.`);
      }
    }
  }
}

process.exit(0);
