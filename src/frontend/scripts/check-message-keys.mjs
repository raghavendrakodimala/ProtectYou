#!/usr/bin/env node
// Message-key check (H52; design: LLD-2.11 T-SPA, Angular "Screen text", LD-31).
// Plain Node; uses only the TypeScript compiler API of the existing `typescript` dev dependency.
// Run from anywhere (after `npm ci --prefix src/frontend`): node src/frontend/scripts/check-message-keys.mjs
//
// Fails (exit 1) when:
//   - an en.json leaf is not a string, has malformed placeholders or contains markup;
//   - an en.json leaf outside `enum.*` is never used (literal keys found in sources under src/app,
//     spec files excluded);
//   - an `enum.<family>` object does not have exactly the members of its union in
//     src/app/core/models/api.models.ts (read through the TypeScript compiler API);
//   - a literal t('key', { … }) call (TypeScript, HTML templates or inline templates) names an unknown
//     key or does not pass exactly the template's placeholder names;
//   - a plural family (design C2, ui-spec §9.8: an object whose members are all CLDR plural categories,
//     zero, one, two, few, many, other) has no `other` form, or its forms differ in placeholder names;
//   - a literal plural('key', count, { … }) call names a key that is not a plural family or does not
//     pass exactly the family's placeholder names (`count` is always passed, so it is never missing);
//   - a sibling <lang>.json does not have the same keys and placeholder names as en.json (a plural
//     family may have its own language's categories, `other` always among them).

import { readdirSync, readFileSync, existsSync } from 'node:fs';
import { createRequire } from 'node:module';
import { dirname, join, relative, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const frontendRoot = resolve(dirname(fileURLToPath(import.meta.url)), '..');
const appRoot = join(frontendRoot, 'src', 'app');
const messagesDir = join(appRoot, 'core', 'i18n', 'messages');
const apiModelsPath = join(appRoot, 'core', 'models', 'api.models.ts');

const require = createRequire(join(frontendRoot, 'package.json'));
let ts;
try {
  ts = require('typescript');
} catch {
  console.error('check-message-keys: the `typescript` dev dependency is not installed; run `npm ci --prefix src/frontend` first');
  process.exit(2);
}

const errors = [];
const rel = (p) => relative(frontendRoot, p);

// ---------------------------------------------------------------------------------------------
// Catalogue
// ---------------------------------------------------------------------------------------------

/** Placeholder names of a template: `{name}` or `{name:spec}`; `{{` and `}}` are literal braces. */
function placeholders(template) {
  const names = new Set();
  let i = 0;
  while (i < template.length) {
    const c = template[i];
    if (c === '{') {
      if (template[i + 1] === '{') {
        i += 2;
        continue;
      }
      const end = template.indexOf('}', i + 1);
      if (end < 0) return { names, error: 'unclosed brace' };
      const body = template.slice(i + 1, end);
      const m = /^([A-Za-z][A-Za-z0-9]*)(?::(time|date|dateTime))?$/.exec(body);
      if (!m) return { names, error: `malformed placeholder "{${body}}"` };
      names.add(m[1]);
      i = end + 1;
      continue;
    }
    if (c === '}') {
      if (template[i + 1] === '}') {
        i += 2;
        continue;
      }
      return { names, error: 'unmatched closing brace' };
    }
    i++;
  }
  return { names, error: null };
}

/** CLDR plural categories (`Intl.PluralRules.select`); `other` is required in every plural family. */
const PLURAL_CATEGORIES = new Set(['zero', 'one', 'two', 'few', 'many', 'other']);

const isPluralFamily = (obj) => {
  const keys = Object.keys(obj);
  return keys.length > 0 && keys.every((k) => PLURAL_CATEGORIES.has(k) && typeof obj[k] === 'string');
};

function loadCatalogue(path) {
  let json;
  try {
    json = JSON.parse(readFileSync(path, 'utf8'));
  } catch (e) {
    errors.push(`${rel(path)}: not valid JSON (${e.message})`);
    return null;
  }
  if (!json || typeof json !== 'object' || Array.isArray(json)) {
    errors.push(`${rel(path)}: the catalogue must be a JSON object`);
    return null;
  }
  const leaves = new Map(); // key -> { value, names }
  const families = new Map(); // plural family base key -> placeholder names of its `other` form
  const visit = (obj, prefix) => {
    if (prefix && isPluralFamily(obj)) {
      if (!Object.hasOwn(obj, 'other')) errors.push(`${rel(path)}: "${prefix}": a plural family must have an "other" form`);
      else families.set(prefix, placeholders(obj.other).names);
    }
    for (const [k, v] of Object.entries(obj)) {
      const key = prefix ? `${prefix}.${k}` : k;
      if (typeof v === 'string') {
        const { names, error } = placeholders(v);
        if (error) errors.push(`${rel(path)}: "${key}": ${error}`);
        if (/<[A-Za-z/]|&[A-Za-z#][A-Za-z0-9]*;/.test(v)) errors.push(`${rel(path)}: "${key}": markup is not allowed in a catalogue value`);
        leaves.set(key, { value: v, names });
      } else if (v && typeof v === 'object' && !Array.isArray(v)) {
        visit(v, key);
      } else {
        errors.push(`${rel(path)}: "${key}": a leaf must be a string`);
      }
    }
  };
  visit(json, '');
  for (const [base, names] of families) {
    const want = [...names].sort().join(',');
    for (const category of PLURAL_CATEGORIES) {
      const leaf = leaves.get(`${base}.${category}`);
      if (leaf && [...leaf.names].sort().join(',') !== want) {
        errors.push(`${rel(path)}: "${base}.${category}": placeholders {${[...leaf.names].sort().join(',')}} differ from "${base}.other" {${want}}`);
      }
    }
  }
  return { json, leaves, families };
}

/** The plural family base of a leaf key (`a.b.one` -> `a.b`), or null. */
function pluralBase(catalogue, key) {
  const dot = key.lastIndexOf('.');
  if (dot < 0 || !PLURAL_CATEGORIES.has(key.slice(dot + 1))) return null;
  const base = key.slice(0, dot);
  return catalogue.families.has(base) ? base : null;
}

const enPath = join(messagesDir, 'en.json');
const en = loadCatalogue(enPath);
if (!en) finish();

// ---------------------------------------------------------------------------------------------
// Sources: literal keys and t() calls
// ---------------------------------------------------------------------------------------------

function* walk(dir) {
  for (const entry of readdirSync(dir, { withFileTypes: true })) {
    const full = join(dir, entry.name);
    if (entry.isDirectory()) yield* walk(full);
    else if (entry.isFile()) yield full;
  }
}

const sourceFiles = [...walk(appRoot)].filter(
  (f) => (f.endsWith('.ts') && !f.endsWith('.spec.ts') && !f.endsWith('.d.ts')) || f.endsWith('.html'),
);

const usedKeys = new Set();
const KEY_LITERAL = /(['"`])([A-Za-z][A-Za-z0-9_]*(?:\.[A-Za-z0-9_]+)+)\1/g;

/** Checks one t(...) call node: key known, placeholder names passed exactly. */
function checkTCall(call, where) {
  const [keyArg, paramsArg] = call.arguments;
  if (!keyArg || !(ts.isStringLiteral(keyArg) || ts.isNoSubstitutionTemplateLiteral(keyArg))) return;
  const key = keyArg.text;
  const leaf = en.leaves.get(key);
  if (!leaf) {
    errors.push(`${where}: t('${key}'): unknown message key`);
    return;
  }
  let passed;
  if (!paramsArg) passed = new Set();
  else if (ts.isObjectLiteralExpression(paramsArg)) {
    passed = new Set();
    for (const p of paramsArg.properties) {
      if ((ts.isPropertyAssignment(p) || ts.isShorthandPropertyAssignment(p) || ts.isMethodDeclaration(p)) &&
        (ts.isIdentifier(p.name) || ts.isStringLiteral(p.name))) {
        passed.add(p.name.text);
      } else {
        errors.push(`${where}: t('${key}', { … }): spread or computed parameter names cannot be checked`);
        return;
      }
    }
  } else return; // parameters held in a variable: not a literal call
  reportParamDiff(`${where}: t('${key}')`, leaf.names, passed);
}

/** Checks one plural(key, count, args) call node: key is a plural family, placeholder names passed exactly. */
function checkPluralCall(call, where) {
  const [keyArg, , paramsArg] = call.arguments;
  if (!keyArg || !(ts.isStringLiteral(keyArg) || ts.isNoSubstitutionTemplateLiteral(keyArg))) return;
  const key = keyArg.text;
  const expected = en.families.get(key);
  if (!expected) {
    errors.push(`${where}: plural('${key}'): not a plural family (an object of CLDR categories with "other")`);
    return;
  }
  const passed = new Set(['count']);
  if (paramsArg) {
    if (!ts.isObjectLiteralExpression(paramsArg)) return; // parameters held in a variable: not a literal call
    for (const p of paramsArg.properties) {
      if ((ts.isPropertyAssignment(p) || ts.isShorthandPropertyAssignment(p)) && (ts.isIdentifier(p.name) || ts.isStringLiteral(p.name))) {
        passed.add(p.name.text);
      } else {
        errors.push(`${where}: plural('${key}', …, { … }): spread or computed parameter names cannot be checked`);
        return;
      }
    }
  }
  // `count` is always passed and may go unused (a form can show the number as `{days}`).
  reportParamDiff(`${where}: plural('${key}')`, expected, passed, new Set(['count']));
}

function reportParamDiff(label, expected, passed, optional = new Set()) {
  const missing = [...expected].filter((n) => !passed.has(n));
  const extra = [...passed].filter((n) => !expected.has(n) && !optional.has(n));
  if (missing.length || extra.length) {
    errors.push(
      `${label}: placeholder names differ from the template` +
        (missing.length ? `; missing {${missing.join('}, {')}}` : '') +
        (extra.length ? `; extra ${extra.join(', ')}` : ''),
    );
  }
}

/** `t` or `plural` when the callee is `t(…)`, `x.t(…)`, `plural(…)` or `x.plural(…)`; otherwise null. */
const messageCallee = (expr) => {
  const name = ts.isIdentifier(expr)
    ? expr.text
    : ts.isPropertyAccessExpression(expr) || ts.isPropertyAccessChain?.(expr)
      ? expr.name.text
      : null;
  return name === 't' || name === 'plural' ? name : null;
};

function checkMessageCall(call, where) {
  const kind = messageCallee(call.expression);
  if (kind === 't') checkTCall(call, where);
  else if (kind === 'plural') checkPluralCall(call, where);
}

function checkTCallsInTree(node, sf, file) {
  const visit = (n) => {
    if (ts.isCallExpression(n) && messageCallee(n.expression)) {
      const { line } = sf.getLineAndCharacterOfPosition(n.getStart(sf));
      checkMessageCall(n, `${rel(file)}:${line + 1}`);
    }
    ts.forEachChild(n, visit);
  };
  visit(sf);
}

/** Finds t(...) and plural(...) calls inside Angular template text and checks each as a parsed expression. */
function checkTCallsInTemplate(text, file, lineOffset) {
  const re = /(?<![A-Za-z0-9_$])(t|plural)\s*\(/g;
  for (const m of text.matchAll(re)) {
    const open = m.index + m[0].length - 1;
    let depth = 0;
    let quote = null;
    let end = -1;
    for (let j = open; j < text.length; j++) {
      const c = text[j];
      if (quote) {
        if (c === '\\') j++;
        else if (c === quote) quote = null;
      } else if (c === "'" || c === '"' || c === '`') quote = c;
      else if (c === '(') depth++;
      else if (c === ')' && --depth === 0) {
        end = j;
        break;
      }
    }
    if (end < 0) continue;
    const snippet = `${m[1]}${text.slice(open, end + 1)};`;
    const sf = ts.createSourceFile('template-expression.ts', snippet, ts.ScriptTarget.Latest, true);
    const stmt = sf.statements[0];
    if (!stmt || !ts.isExpressionStatement(stmt) || !ts.isCallExpression(stmt.expression)) continue;
    const line = lineOffset + text.slice(0, m.index).split('\n').length;
    checkMessageCall(stmt.expression, `${rel(file)}:${line}`);
  }
}

for (const file of sourceFiles) {
  const text = readFileSync(file, 'utf8');
  for (const m of text.matchAll(KEY_LITERAL)) usedKeys.add(m[2]);
  if (file.endsWith('.html')) {
    checkTCallsInTemplate(text, file, 0);
    continue;
  }
  const sf = ts.createSourceFile(file, text, ts.ScriptTarget.Latest, true);
  checkTCallsInTree(sf, sf, file);
  // Inline component templates: `template: '…'` / `template: \`…\``.
  const visit = (n) => {
    if (ts.isPropertyAssignment(n) && ts.isIdentifier(n.name) && n.name.text === 'template' &&
      (ts.isStringLiteral(n.initializer) || ts.isNoSubstitutionTemplateLiteral(n.initializer))) {
      const { line } = sf.getLineAndCharacterOfPosition(n.initializer.getStart(sf));
      checkTCallsInTemplate(n.initializer.text, file, line);
    }
    ts.forEachChild(n, visit);
  };
  visit(sf);
}

// Every leaf outside enum.* must be used literally; a plural form is used when its family's base key is.
for (const key of en.leaves.keys()) {
  if (key.startsWith('enum.')) continue;
  const base = pluralBase(en, key);
  if (!usedKeys.has(key) && !(base && usedKeys.has(base))) errors.push(`${rel(enPath)}: "${key}" is not used in any source under src/app`);
}

// ---------------------------------------------------------------------------------------------
// enum.* families against the unions of api.models.ts
// ---------------------------------------------------------------------------------------------

// Families whose union in api.models.ts is not the PascalCase of the family name.
const UNION_ALIASES = { flag: 'NeedsAttentionFlag' };

const enumRoot = en.json.enum;
if (enumRoot !== undefined) {
  if (!enumRoot || typeof enumRoot !== 'object' || Array.isArray(enumRoot)) {
    errors.push(`${rel(enPath)}: "enum" must be an object of families`);
  } else if (Object.keys(enumRoot).length) {
    if (!existsSync(apiModelsPath)) {
      errors.push(`${rel(enPath)}: enum.* families exist but ${rel(apiModelsPath)} is missing`);
    } else {
      const sf = ts.createSourceFile(apiModelsPath, readFileSync(apiModelsPath, 'utf8'), ts.ScriptTarget.Latest, true);
      const unions = new Map(); // type name -> Set of string literal members
      for (const stmt of sf.statements) {
        if (!ts.isTypeAliasDeclaration(stmt)) continue;
        const types = ts.isUnionTypeNode(stmt.type) ? stmt.type.types : [stmt.type];
        const members = [];
        let allLiterals = true;
        for (const t of types) {
          if (ts.isLiteralTypeNode(t) && ts.isStringLiteral(t.literal)) members.push(t.literal.text);
          else allLiterals = false;
        }
        if (allLiterals && members.length) unions.set(stmt.name.text, new Set(members));
      }
      for (const [family, values] of Object.entries(enumRoot)) {
        if (!values || typeof values !== 'object' || Array.isArray(values)) {
          errors.push(`${rel(enPath)}: "enum.${family}" must be an object of values`);
          continue;
        }
        // Exact match only (E-T9.01, E-T9.01a): the PascalCase of the family, or its UNION_ALIASES entry.
        const typeName = UNION_ALIASES[family] ?? family[0].toUpperCase() + family.slice(1);
        const union = unions.get(typeName);
        if (!union) {
          errors.push(`${rel(enPath)}: "enum.${family}" has no string-literal union "${typeName}" in ${rel(apiModelsPath)}`);
          continue;
        }
        const keys = new Set(Object.keys(values));
        for (const v of union) if (!keys.has(v)) errors.push(`${rel(enPath)}: "enum.${family}.${v}" is missing (member of ${typeName})`);
        for (const k of keys) if (!union.has(k)) errors.push(`${rel(enPath)}: "enum.${family}.${k}" is not a member of ${typeName}`);
      }
    }
  }
}

// ---------------------------------------------------------------------------------------------
// Sibling languages
// ---------------------------------------------------------------------------------------------

for (const name of readdirSync(messagesDir)) {
  if (!name.endsWith('.json') || name === 'en.json') continue;
  const path = join(messagesDir, name);
  const other = loadCatalogue(path);
  if (!other) continue;
  for (const [base, names] of en.families) {
    const theirs = other.families.get(base);
    if (!theirs) {
      errors.push(`${rel(path)}: "${base}" is missing or not a plural family with an "other" form (a plural family in en.json)`);
      continue;
    }
    const a = [...names].sort().join(',');
    const b = [...theirs].sort().join(',');
    if (a !== b) errors.push(`${rel(path)}: "${base}": placeholders {${b}} differ from en.json {${a}}`);
  }
  for (const [key, leaf] of en.leaves) {
    if (pluralBase(en, key)) continue; // compared per family above
    const o = other.leaves.get(key);
    if (!o) {
      errors.push(`${rel(path)}: "${key}" is missing (present in en.json)`);
      continue;
    }
    const a = [...leaf.names].sort().join(',');
    const b = [...o.names].sort().join(',');
    if (a !== b) errors.push(`${rel(path)}: "${key}": placeholders {${b}} differ from en.json {${a}}`);
  }
  for (const key of other.leaves.keys()) {
    const base = pluralBase(other, key);
    if (base && en.families.has(base)) continue; // a language's own plural categories
    if (!en.leaves.has(key)) errors.push(`${rel(path)}: "${key}" is not in en.json`);
  }
}

finish();

function finish() {
  if (errors.length) {
    console.error(`check-message-keys: ${errors.length} finding(s) (T-SPA):`);
    for (const e of errors) console.error(`  ${e}`);
    process.exit(1);
  }
  console.log(`check-message-keys: ok (${en.leaves.size} key(s) in en.json, ${sourceFiles.length} source file(s) scanned)`);
  process.exit(0);
}
