#!/usr/bin/env node
// AI-SDK deny-list check (HLD-8.2 K4; design: Supply chain and CI "Checks"; SEC-14, NFR-17).
// Plain Node, no package. Fails (exit 1) if any .csproj, Directory.Packages.props or package.json
// in the repository names a denied package. Run from anywhere: node scripts/check-deny-list.mjs

import { readdirSync, readFileSync } from 'node:fs';
import { dirname, join, relative, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const repoRoot = resolve(dirname(fileURLToPath(import.meta.url)), '..');

// Denied names (design list). A trailing * is a prefix match. NuGet ids are case-insensitive,
// so every pattern is compared case-insensitively in both ecosystems.
const DENIED = [
  'Microsoft.Extensions.AI*',
  'Microsoft.SemanticKernel*',
  'OpenAI',
  'Azure.AI.OpenAI',
  'LangChain*',
  'openai',
  '@langchain/*',
  '@anthropic-ai/*',
];

// Directories that hold no project manifest of ours (build output, installed packages, tooling state).
const SKIP_DIRS = new Set(['.git', 'node_modules', 'bin', 'obj', '.angular', 'dist', '.vs', '.vscode', '.idea', '.claude', 'TestResults', 'artifacts']);

const PACKAGE_JSON_SECTIONS = ['dependencies', 'devDependencies', 'peerDependencies', 'optionalDependencies', 'overrides', 'resolutions'];

function deniedBy(name) {
  const n = name.trim().toLowerCase();
  return DENIED.find((pattern) => {
    const p = pattern.toLowerCase();
    return p.endsWith('*') ? n.startsWith(p.slice(0, -1)) : n === p;
  });
}

function* walk(dir) {
  for (const entry of readdirSync(dir, { withFileTypes: true })) {
    if (entry.isDirectory()) {
      if (!SKIP_DIRS.has(entry.name)) yield* walk(join(dir, entry.name));
    } else if (entry.isFile()) {
      yield join(dir, entry.name);
    }
  }
}

function msbuildNames(text) {
  // <PackageReference Include="X" .../>, <PackageVersion Include="X" .../>, Update="X", GlobalPackageReference.
  const names = [];
  const re = /<\s*(?:PackageReference|PackageVersion|GlobalPackageReference)\b[^>]*?\b(?:Include|Update)\s*=\s*"([^"]+)"/gis;
  for (const m of text.matchAll(re)) {
    for (const part of m[1].split(';')) if (part.trim()) names.push(part.trim());
  }
  return names;
}

function packageJsonNames(text, file) {
  let json;
  try {
    json = JSON.parse(text);
  } catch (e) {
    throw new Error(`${file}: not valid JSON (${e.message})`);
  }
  const names = [];
  const collect = (obj) => {
    if (!obj || typeof obj !== 'object') return;
    for (const [key, value] of Object.entries(obj)) {
      names.push(key);
      if (value && typeof value === 'object') collect(value); // nested overrides
    }
  };
  for (const section of PACKAGE_JSON_SECTIONS) collect(json[section]);
  for (const name of [json.bundleDependencies, json.bundledDependencies].flat()) if (typeof name === 'string') names.push(name);
  return names;
}

const findings = [];
let scanned = 0;
for (const file of walk(repoRoot)) {
  const base = file.split(/[\\/]/).pop();
  let names;
  if (base.endsWith('.csproj') || base === 'Directory.Packages.props') {
    names = msbuildNames(readFileSync(file, 'utf8'));
  } else if (base === 'package.json') {
    names = packageJsonNames(readFileSync(file, 'utf8'), file);
  } else {
    continue;
  }
  scanned++;
  for (const name of names) {
    const pattern = deniedBy(name);
    if (pattern) findings.push(`${relative(repoRoot, file)}: "${name}" matches denied "${pattern}"`);
  }
}

if (findings.length) {
  console.error(`check-deny-list: ${findings.length} denied package reference(s):`);
  for (const f of findings) console.error(`  ${f}`);
  process.exit(1);
}
console.log(`check-deny-list: ok (${scanned} manifest(s) scanned, no denied package)`);
