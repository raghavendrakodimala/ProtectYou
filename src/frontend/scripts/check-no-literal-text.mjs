#!/usr/bin/env node
// No-literal-text check (H52; design: LLD-2.11 T-LIT incl. R7.1-3, Angular "Screen text", HLD-6.15).
// Plain Node, no package. Run from anywhere: node src/frontend/scripts/check-no-literal-text.mjs
//
// *.html under src/frontend/src (and inline `template:` literals of components):
//   - fails on a text node outside interpolation that contains a letter or digit (one word included);
//     Angular control-flow syntax (@if, @for, @let, block braces) and HTML entities are not text;
//   - fails on a literal aria-label, title, placeholder or alt value (and the other text-bearing aria-*
//     attributes), or on such an attribute bound to a bare string literal;
//   - <mat-icon>: ligature text is allowed only when the element carries aria-hidden="true";
//     a <mat-icon> without it fails;
//   - fails on a string literal with a letter and a space inside an interpolation or property binding.
// *.ts under src/frontend/src/app (except core/models, core/api, testing, *.spec.ts):
//   - fails on any string or template literal with a letter and a space;
//   - fails on any string or template literal containing a letter passed directly as the message
//     argument of MatSnackBar.open, LiveAnnouncer.announce or Title.setTitle, passed directly as the
//     action label (second argument) of MatSnackBar.open (E-T0.10(a), T9.01a), or placed in the
//     `data` of a MatDialog.open call.
// A TypeScript line ending `// text-ok: <reason>` is exempt.

import { readdirSync, readFileSync } from 'node:fs';
import { dirname, join, relative, resolve, sep } from 'node:path';
import { fileURLToPath } from 'node:url';

const frontendRoot = resolve(dirname(fileURLToPath(import.meta.url)), '..');
const srcRoot = join(frontendRoot, 'src');
const appRoot = join(srcRoot, 'app');
// Spec-only code is exempt: wire models, the API paths and src/app/testing (fixtures the specs import, never built into the app).
const TS_EXEMPT_DIRS = [
  join(appRoot, 'core', 'models') + sep, join(appRoot, 'core', 'api') + sep, join(appRoot, 'testing') + sep,
];

const LETTER = /\p{L}/u;
const LETTER_OR_DIGIT = /[\p{L}\p{N}]/u;
const WHITESPACE = /\s/;
const TEXT_OK = /\/\/\s*text-ok:\s*\S.*$/;

const findings = [];
const report = (file, line, message) => findings.push({ file: relative(frontendRoot, file), line, message });

// ---------------------------------------------------------------------------------------------
// Shared helpers
// ---------------------------------------------------------------------------------------------

function lineStarts(text) {
  const starts = [0];
  for (let i = 0; i < text.length; i++) if (text[i] === '\n') starts.push(i + 1);
  return starts;
}

function lineAt(starts, offset) {
  let lo = 0;
  let hi = starts.length - 1;
  while (lo < hi) {
    const mid = (lo + hi + 1) >> 1;
    if (starts[mid] <= offset) lo = mid;
    else hi = mid - 1;
  }
  return lo + 1;
}

/** String literals ('…', "…", `…` without substitutions) found in an Angular template expression. */
function expressionLiterals(expr) {
  const out = [];
  const re = /'((?:[^'\\]|\\.)*)'|"((?:[^"\\]|\\.)*)"|`((?:[^`\\]|\\.)*)`/g;
  for (const m of expr.matchAll(re)) out.push(m[1] ?? m[2] ?? m[3] ?? '');
  return out;
}

const hasSpacedText = (s) => LETTER.test(s) && WHITESPACE.test(s);

// ---------------------------------------------------------------------------------------------
// HTML templates
// ---------------------------------------------------------------------------------------------

const VOID_ELEMENTS = new Set(['area', 'base', 'br', 'col', 'embed', 'hr', 'img', 'input', 'link', 'meta', 'source', 'track', 'wbr']);
const RAW_TEXT_ELEMENTS = new Set(['script', 'style']);
const TEXT_ATTRIBUTES = new Set([
  'aria-label', 'title', 'placeholder', 'alt',
  'aria-description', 'aria-roledescription', 'aria-valuetext', 'aria-placeholder',
]);
const STYLE_BINDINGS = /^(class|ngclass|style|ngstyle|attr\.class|attr\.style)$|^(class|style)\./;

/** Same-length blank for a removed span (newlines kept, so offsets still map to lines). */
const blank = (s) => s.replace(/[^\n]/g, ' ');

/**
 * Text of an attribute value or text node with interpolations, entities and control flow blanked out.
 * The result has the same length as the input, so an offset in it is an offset in the source.
 */
function stripTemplateSyntax(text, onExpression) {
  let out = '';
  let i = 0;
  while (i < text.length) {
    if (text.startsWith('{{', i)) {
      const end = text.indexOf('}}', i + 2);
      const stop = end < 0 ? text.length : end;
      onExpression(text.slice(i + 2, stop), i + 2);
      const next = end < 0 ? text.length : end + 2;
      out += blank(text.slice(i, next));
      i = next;
      continue;
    }
    if (text[i] === '@') {
      const m = /^@(else\s+if|if|else|for|empty|switch|case|default|defer|placeholder|loading|error|let)\b/.exec(text.slice(i));
      if (m) {
        let j = i + m[0].length;
        if (m[1] === 'let') {
          const semi = text.indexOf(';', j);
          const stop = semi < 0 ? text.length : semi;
          onExpression(text.slice(j, stop), j);
          const next = semi < 0 ? text.length : semi + 1;
          out += blank(text.slice(i, next));
          i = next;
          continue;
        }
        while (j < text.length && WHITESPACE.test(text[j])) j++;
        if (text[j] === '(') {
          let depth = 0;
          const open = j;
          let quote = null;
          for (; j < text.length; j++) {
            const c = text[j];
            if (quote) {
              if (c === '\\') j++;
              else if (c === quote) quote = null;
            } else if (c === "'" || c === '"' || c === '`') quote = c;
            else if (c === '(') depth++;
            else if (c === ')' && --depth === 0) {
              j++;
              break;
            }
          }
          onExpression(text.slice(open + 1, j - 1), open + 1);
        }
        out += blank(text.slice(i, j));
        i = j;
        continue;
      }
    }
    out += text[i] === '{' || text[i] === '}' ? ' ' : text[i];
    i++;
  }
  return out.replace(/&(?:[a-z][a-z0-9]*|#\d+|#x[0-9a-f]+);/gi, blank);
}

function parseAttributes(src, i) {
  // Returns { attrs: [{ name, value, offset }], end, selfClosing } with `end` just after '>'.
  const attrs = [];
  const n = src.length;
  while (i < n) {
    while (i < n && WHITESPACE.test(src[i])) i++;
    if (src[i] === '>') return { attrs, end: i + 1, selfClosing: false };
    if (src[i] === '/' && src[i + 1] === '>') return { attrs, end: i + 2, selfClosing: true };
    if (src[i] === '/') {
      i++;
      continue;
    }
    const nameStart = i;
    while (i < n && !WHITESPACE.test(src[i]) && !'=>"\''.includes(src[i]) && !(src[i] === '/' && src[i + 1] === '>')) i++;
    const name = src.slice(nameStart, i);
    if (!name) {
      i++;
      continue;
    }
    while (i < n && WHITESPACE.test(src[i])) i++;
    let value = null;
    let offset = nameStart;
    if (src[i] === '=') {
      i++;
      while (i < n && WHITESPACE.test(src[i])) i++;
      if (src[i] === '"' || src[i] === "'") {
        const q = src[i];
        const end = src.indexOf(q, i + 1);
        offset = i + 1;
        value = src.slice(i + 1, end < 0 ? n : end);
        i = end < 0 ? n : end + 1;
      } else {
        const vs = i;
        while (i < n && !WHITESPACE.test(src[i]) && src[i] !== '>') i++;
        offset = vs;
        value = src.slice(vs, i);
      }
    }
    attrs.push({ name, value, offset });
  }
  return { attrs, end: n, selfClosing: false };
}

function checkHtml(src, file, starts, baseOffset) {
  const at = (offset) => lineAt(starts, baseOffset + offset);
  const checkExpression = (expr, offset) => {
    for (const lit of expressionLiterals(expr)) {
      if (hasSpacedText(lit)) report(file, at(offset), `string literal with text in a template expression: '${lit}'`);
    }
  };
  const stack = []; // { name, iconHidden }
  const n = src.length;
  let i = 0;
  let textStart = 0;

  const flushText = (end) => {
    if (end <= textStart) return;
    const raw = src.slice(textStart, end);
    const top = stack[stack.length - 1];
    const remaining = stripTemplateSyntax(raw, (expr, off) => checkExpression(expr, textStart + off));
    if (!LETTER_OR_DIGIT.test(remaining)) return;
    if (top && top.name === 'mat-icon') return; // ligature name: allowed with aria-hidden="true", else the tag is reported
    const lead = remaining.search(LETTER_OR_DIGIT);
    report(file, at(textStart + lead), `literal text outside interpolation: "${remaining.trim().replace(/\s+/g, ' ')}"`);
  };

  while (i < n) {
    if (src.startsWith('<!--', i)) {
      flushText(i);
      const end = src.indexOf('-->', i + 4);
      i = end < 0 ? n : end + 3;
      textStart = i;
      continue;
    }
    if (src[i] === '<' && /[A-Za-z!/]/.test(src[i + 1] ?? '')) {
      flushText(i);
      if (src[i + 1] === '!') {
        // <!doctype …>
        const end = src.indexOf('>', i);
        i = end < 0 ? n : end + 1;
        textStart = i;
        continue;
      }
      if (src[i + 1] === '/') {
        const m = /^<\/\s*([^\s>]+)\s*>/.exec(src.slice(i));
        const name = m ? m[1].toLowerCase() : '';
        const idx = stack.map((e) => e.name).lastIndexOf(name);
        if (idx >= 0) stack.length = idx;
        i += m ? m[0].length : 2;
        textStart = i;
        continue;
      }
      const m = /^<([A-Za-z][^\s/>]*)/.exec(src.slice(i));
      const name = m[1].toLowerCase();
      const tagOffset = i;
      const { attrs, end, selfClosing } = parseAttributes(src, i + m[0].length);
      i = end;

      let iconHidden = false;
      for (const { name: rawName, value, offset } of attrs) {
        const attr = rawName.toLowerCase();
        if (attr === 'aria-hidden' && value === 'true') iconHidden = true;
        const bound = /^\[(?:attr\.)?([^\]]+)\]$/.exec(attr);
        if (value === null) continue;
        if (bound) {
          const target = bound[1];
          if (TEXT_ATTRIBUTES.has(target)) {
            const lits = /^\s*(['"`])(.*)\1\s*$/s.exec(value);
            if (lits && LETTER.test(lits[2])) report(file, at(offset), `${rawName} bound to a literal: ${value.trim()}`);
          }
          if (!STYLE_BINDINGS.test(target) && !/^\[\(/.test(rawName)) checkExpression(value, offset);
          continue;
        }
        if (/^[(*#@]/.test(attr)) continue; // event bindings, structural directives, references, animations
        const remaining = stripTemplateSyntax(value, (expr, off) => checkExpression(expr, offset + off));
        if (TEXT_ATTRIBUTES.has(attr) && LETTER_OR_DIGIT.test(remaining)) {
          report(file, at(offset), `literal ${rawName} value: "${value}"`);
        }
      }
      if (name === 'mat-icon' && !iconHidden) {
        report(file, at(tagOffset), '<mat-icon> without aria-hidden="true"');
      }
      if (RAW_TEXT_ELEMENTS.has(name) && !selfClosing) {
        const close = src.toLowerCase().indexOf(`</${name}`, i);
        i = close < 0 ? n : close;
        textStart = i;
        continue;
      }
      if (!selfClosing && !VOID_ELEMENTS.has(name)) stack.push({ name, iconHidden });
      textStart = i;
      continue;
    }
    if (src.startsWith('{{', i)) {
      const end = src.indexOf('}}', i + 2);
      i = end < 0 ? n : end + 2;
      continue;
    }
    i++;
  }
  flushText(n);
}

// ---------------------------------------------------------------------------------------------
// TypeScript
// ---------------------------------------------------------------------------------------------

const REGEX_AFTER_KEYWORD = new Set(['return', 'typeof', 'instanceof', 'in', 'of', 'new', 'delete', 'void', 'throw', 'case', 'do', 'else', 'yield', 'await']);

function lexTs(src) {
  const n = src.length;
  let i = 0;

  const regexAllowed = (toks) => {
    const prev = toks[toks.length - 1];
    if (!prev) return true;
    if (prev.type === 'punct') return !')]}'.includes(prev.value);
    if (prev.type === 'ident') return REGEX_AFTER_KEYWORD.has(prev.value);
    return false;
  };

  function lex(endAtBrace) {
    const toks = [];
    let depth = 0;
    while (i < n) {
      const c = src[i];
      if (WHITESPACE.test(c)) {
        i++;
        continue;
      }
      if (c === '/' && src[i + 1] === '/') {
        const e = src.indexOf('\n', i);
        i = e < 0 ? n : e;
        continue;
      }
      if (c === '/' && src[i + 1] === '*') {
        const e = src.indexOf('*/', i + 2);
        i = e < 0 ? n : e + 2;
        continue;
      }
      if (c === '"' || c === "'") {
        const start = i++;
        let value = '';
        while (i < n && src[i] !== c && src[i] !== '\n') {
          if (src[i] === '\\') {
            value += src.slice(i, i + 2);
            i += 2;
            continue;
          }
          value += src[i++];
        }
        i++;
        toks.push({ type: 'string', value, start, end: i, quasis: [value] });
        continue;
      }
      if (c === '`') {
        const start = i++;
        const quasis = [];
        const exprs = [];
        let cur = '';
        while (i < n) {
          if (src[i] === '\\') {
            cur += src.slice(i, i + 2);
            i += 2;
            continue;
          }
          if (src[i] === '`') {
            i++;
            break;
          }
          if (src[i] === '$' && src[i + 1] === '{') {
            quasis.push(cur);
            cur = '';
            i += 2;
            exprs.push(lex(true));
            continue;
          }
          cur += src[i++];
        }
        quasis.push(cur);
        toks.push({ type: 'template', value: quasis.join(''), start, end: i, quasis, exprs });
        continue;
      }
      if (c === '/' && regexAllowed(toks)) {
        const start = i++;
        let inClass = false;
        while (i < n) {
          const ch = src[i];
          if (ch === '\\') {
            i += 2;
            continue;
          }
          if (ch === '\n') break;
          if (inClass) {
            if (ch === ']') inClass = false;
          } else if (ch === '[') inClass = true;
          else if (ch === '/') {
            i++;
            break;
          }
          i++;
        }
        while (i < n && /[a-z]/i.test(src[i])) i++;
        toks.push({ type: 'regex', value: src.slice(start, i), start, end: i });
        continue;
      }
      if (/[\p{L}_$]/u.test(c)) {
        const start = i;
        while (i < n && /[\p{L}\p{N}_$]/u.test(src[i])) i++;
        toks.push({ type: 'ident', value: src.slice(start, i), start, end: i });
        continue;
      }
      if (/[0-9]/.test(c)) {
        const start = i;
        while (i < n && /[0-9a-zA-Z_.]/.test(src[i])) i++;
        toks.push({ type: 'number', value: src.slice(start, i), start, end: i });
        continue;
      }
      if (c === '{') depth++;
      if (c === '}') {
        if (endAtBrace && depth === 0) {
          i++;
          return toks;
        }
        depth--;
      }
      toks.push({ type: 'punct', value: c, start: i, end: i + 1 });
      i++;
    }
    return toks;
  }

  return lex(false);
}

const isLiteral = (t) => t && (t.type === 'string' || t.type === 'template');
const isPunct = (t, v) => t && t.type === 'punct' && t.value === v;
const OPENERS = { '(': ')', '[': ']', '{': '}' };

/** Index of the token closing the bracket opened at `open`. */
function matching(toks, open) {
  let depth = 0;
  for (let k = open; k < toks.length; k++) {
    const t = toks[k];
    if (t.type !== 'punct') continue;
    if (t.value in OPENERS) depth++;
    else if (')]}'.includes(t.value) && --depth === 0) return k;
  }
  return toks.length - 1;
}

/** Splits tokens (exclusive range) into top-level comma-separated arguments. */
function splitArgs(toks, from, to) {
  const args = [];
  let cur = [];
  let depth = 0;
  for (let k = from; k < to; k++) {
    const t = toks[k];
    if (t.type === 'punct') {
      if (t.value in OPENERS) depth++;
      else if (')]}'.includes(t.value)) depth--;
      else if (t.value === ',' && depth === 0) {
        args.push(cur);
        cur = [];
        continue;
      }
    }
    cur.push({ tok: t, depth, index: k });
  }
  if (cur.length) args.push(cur);
  return args;
}

const DISPLAY_SINKS = new Set(['open', 'announce', 'setTitle']);

function checkTs(src, file) {
  const starts = lineStarts(src);
  const lines = src.split('\n');
  const exempt = (line) => TEXT_OK.test(lines[line - 1] ?? '');
  const flagged = new Set();
  const flag = (tok, message) => {
    const startLine = lineAt(starts, tok.start);
    const endLine = lineAt(starts, Math.max(tok.end - 1, tok.start));
    if (exempt(startLine) || exempt(endLine)) return;
    const key = `${tok.start}:${message}`;
    if (flagged.has(key)) return;
    flagged.add(key);
    report(file, startLine, message);
  };
  const handled = new Set(); // literal tokens not subject to the letter-and-space rule

  const analyse = (toks) => {
    for (let k = 0; k < toks.length; k++) {
      const t = toks[k];

      // Module specifiers are not text.
      if (t.type === 'ident' && (t.value === 'from' || t.value === 'import' || t.value === 'require')) {
        const next = isPunct(toks[k + 1], '(') ? toks[k + 2] : toks[k + 1];
        if (isLiteral(next)) handled.add(next);
      }

      // Component metadata: `template:` is checked as HTML; `styles:` is CSS.
      if (t.type === 'ident' && (t.value === 'template' || t.value === 'styles') && isPunct(toks[k + 1], ':')) {
        const v = toks[k + 2];
        if (t.value === 'template' && isLiteral(v)) {
          handled.add(v);
          if (!exempt(lineAt(starts, v.start))) checkHtml(src.slice(v.start + 1, v.end - 1), file, starts, v.start + 1);
        } else if (t.value === 'styles') {
          if (isLiteral(v)) handled.add(v);
          else if (isPunct(v, '[')) {
            const close = matching(toks, k + 2);
            for (let j = k + 3; j < close; j++) if (isLiteral(toks[j])) handled.add(toks[j]);
          }
        }
      }

      // Display sinks: .open( / .announce( / .setTitle(
      if (isPunct(t, '.') && toks[k + 1]?.type === 'ident' && DISPLAY_SINKS.has(toks[k + 1].value)) {
        let p = k + 2;
        if (isPunct(toks[p], '<')) {
          let d = 0;
          for (; p < toks.length; p++) {
            if (isPunct(toks[p], '<')) d++;
            else if (isPunct(toks[p], '>') && --d === 0) {
              p++;
              break;
            }
          }
        }
        if (isPunct(toks[p], '(')) {
          const sink = toks[k + 1].value;
          const close = matching(toks, p);
          const args = splitArgs(toks, p + 1, close);
          const first = args[0] ?? [];
          for (const { tok, depth } of first) {
            if (depth === 0 && isLiteral(tok) && LETTER.test(tok.value)) {
              flag(tok, `literal text passed to a display sink (.${sink}): ${src.slice(tok.start, tok.end)}`);
            }
          }
          if (sink === 'open') {
            // MatSnackBar.open(message, action): the action label is a display sink too (E-T0.10(a)).
            for (const { tok, depth } of args[1] ?? []) {
              if (depth === 0 && isLiteral(tok) && LETTER.test(tok.value)) {
                flag(tok, `literal text passed as the action label of .open: ${src.slice(tok.start, tok.end)}`);
              }
            }
            for (const arg of args.slice(1)) {
              for (let a = 0; a < arg.length; a++) {
                const { tok } = arg[a];
                if (!(tok.type === 'ident' && tok.value === 'data' && isPunct(arg[a + 1]?.tok, ':'))) continue;
                const base = arg[a].depth;
                for (let b = a + 2; b < arg.length; b++) {
                  const v = arg[b];
                  if (v.depth < base || (v.depth === base && isPunct(v.tok, ','))) break;
                  if (v.depth === base && b > a + 2 && isPunct(v.tok, '}')) break;
                  if (!isLiteral(v.tok) || !LETTER.test(v.tok.value)) continue;
                  if (isPunct(arg[b + 1]?.tok, ':')) continue; // property name
                  // Skip literals nested inside a call, e.g. data: { title: m.t('key') }.
                  let insideCall = false;
                  let d = v.depth;
                  for (let c = b - 1; c > a + 1 && d > base; c--) {
                    const ct = arg[c].tok;
                    if (ct.type === 'punct' && ct.value in OPENERS && arg[c].depth === d) {
                      if (ct.value === '(') insideCall = true;
                      d--;
                    }
                  }
                  if (!insideCall) flag(v.tok, `literal text in MatDialog data: ${src.slice(v.tok.start, v.tok.end)}`);
                }
              }
            }
          }
        }
      }

      if (t.type === 'template') for (const e of t.exprs) analyse(e);
    }
  };

  const toks = lexTs(src);
  analyse(toks);

  const rule1 = (list) => {
    for (const t of list) {
      if (isLiteral(t) && !handled.has(t) && t.quasis.some(hasSpacedText)) {
        flag(t, `string literal with text: ${src.slice(t.start, Math.min(t.end, t.start + 80))}`);
      }
      if (t.type === 'template') for (const e of t.exprs) rule1(e);
    }
  };
  rule1(toks);
}

// ---------------------------------------------------------------------------------------------
// Walk
// ---------------------------------------------------------------------------------------------

function* walk(dir) {
  for (const entry of readdirSync(dir, { withFileTypes: true })) {
    const full = join(dir, entry.name);
    if (entry.isDirectory()) yield* walk(full);
    else if (entry.isFile()) yield full;
  }
}

let htmlCount = 0;
let tsCount = 0;
for (const file of walk(srcRoot)) {
  if (file.endsWith('.html')) {
    const text = readFileSync(file, 'utf8');
    checkHtml(text, file, lineStarts(text), 0);
    htmlCount++;
  } else if (
    file.endsWith('.ts') &&
    !file.endsWith('.spec.ts') &&
    !file.endsWith('.d.ts') &&
    file.startsWith(appRoot + sep) &&
    !TS_EXEMPT_DIRS.some((d) => file.startsWith(d))
  ) {
    checkTs(readFileSync(file, 'utf8'), file);
    tsCount++;
  }
}

if (findings.length) {
  console.error(`check-no-literal-text: ${findings.length} literal display text finding(s) (T-LIT):`);
  for (const f of findings) console.error(`  ${f.file}:${f.line}: ${f.message}`);
  process.exit(1);
}
console.log(`check-no-literal-text: ok (${htmlCount} template file(s), ${tsCount} TypeScript file(s) scanned)`);
