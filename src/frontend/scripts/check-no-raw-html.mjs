#!/usr/bin/env node
// Raw-HTML check (design: Security "SPA hygiene", SEC-15; Supply chain and CI "Checks").
// Plain Node, no package. Fails (exit 1) on [innerHTML], innerHTML =, outerHTML, insertAdjacentHTML,
// bypassSecurityTrust or document.write anywhere in src/frontend/src.
// Run from anywhere: node src/frontend/scripts/check-no-raw-html.mjs

import { readdirSync, readFileSync } from 'node:fs';
import { dirname, join, relative, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const frontendRoot = resolve(dirname(fileURLToPath(import.meta.url)), '..');
const srcRoot = join(frontendRoot, 'src');

const RULES = [
  { name: '[innerHTML]', re: /\[\s*innerHTML\s*\]/i },
  { name: 'innerHTML =', re: /\binnerHTML\s*(?:\+|\?\?|\|\||&&)?=(?!=)/ },
  { name: 'outerHTML', re: /\bouterHTML\b/ },
  { name: 'insertAdjacentHTML', re: /\binsertAdjacentHTML\b/ },
  { name: 'bypassSecurityTrust', re: /\bbypassSecurityTrust/ },
  { name: 'document.write', re: /\bdocument\s*\.\s*write(?:ln)?\b/ },
];

const BINARY = /\.(png|jpe?g|gif|ico|webp|woff2?|ttf|otf|eot|pdf)$/i;

function* walk(dir) {
  for (const entry of readdirSync(dir, { withFileTypes: true })) {
    const full = join(dir, entry.name);
    if (entry.isDirectory()) yield* walk(full);
    else if (entry.isFile() && !BINARY.test(entry.name)) yield full;
  }
}

const findings = [];
let scanned = 0;
for (const file of walk(srcRoot)) {
  scanned++;
  const lines = readFileSync(file, 'utf8').split(/\r?\n/);
  lines.forEach((line, i) => {
    for (const rule of RULES) {
      if (rule.re.test(line)) findings.push(`${relative(frontendRoot, file)}:${i + 1}: ${rule.name}`);
    }
  });
}

if (findings.length) {
  console.error(`check-no-raw-html: ${findings.length} raw-HTML use(s) (SEC-15):`);
  for (const f of findings) console.error(`  ${f}`);
  process.exit(1);
}
console.log(`check-no-raw-html: ok (${scanned} file(s) under src scanned)`);
