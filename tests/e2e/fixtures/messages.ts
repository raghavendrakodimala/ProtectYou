import { readFileSync } from 'node:fs';
import { join } from 'node:path';

/**
 * Display text for assertions comes from the app's own catalogue (H52), never typed into a spec.
 * `t('shell.tabs.mine')` -> "My open claims"; `{name}` placeholders are filled from `params`.
 */
type Tree = { readonly [key: string]: string | Tree };

const catalogue: Tree = JSON.parse(
  readFileSync(join(__dirname, '../../../src/frontend/src/app/core/i18n/messages/en.json'), 'utf8'),
) as Tree;

/** Walks the catalogue; a property name may itself contain dots (the `mirror` keys), so every join is tried. */
function lookup(node: string | Tree | undefined, parts: string[]): string | Tree | undefined {
  if (parts.length === 0) return node;
  if (typeof node !== 'object') return undefined;
  for (let n = 1; n <= parts.length; n++) {
    const next = node[parts.slice(0, n).join('.')];
    if (next !== undefined) {
      const found = lookup(next, parts.slice(n));
      if (found !== undefined) return found;
    }
  }
  return undefined;
}

export function t(key: string, params: Readonly<Record<string, string | number>> = {}): string {
  const node = lookup(catalogue, key.split('.'));
  if (typeof node !== 'string') throw new Error(`No catalogue text for key "${key}"`);
  return node.replace(/\{([A-Za-z][A-Za-z0-9]*)(?::[a-zA-Z]+)?\}/g, (_m, name: string) => String(params[name] ?? `{${name}}`));
}

/** All leaf texts under a catalogue key (for example every `claimAction` label). */
export function textsUnder(key: string): string[] {
  const node = lookup(catalogue, key.split('.'));
  if (typeof node !== 'object') throw new Error(`No catalogue group for key "${key}"`);
  return Object.values(node).filter((v): v is string => typeof v === 'string');
}
