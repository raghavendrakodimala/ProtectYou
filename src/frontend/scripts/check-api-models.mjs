#!/usr/bin/env node
// API contract check (T9.01b; design: Angular "TypeScript interfaces" contract check, TA-14, SAR-4-03, SEC-07).
// Reads the exported interfaces of src/app/core/models/api.models.ts with the TypeScript compiler API (the existing
// `typescript` dev dependency, no new package) and compares their property names with the schemas of
// artifacts/openapi/v1.json (written by OpenApiExportTest, T8.08). Fails (exit 1) on:
//   - a missing or extra property on any paired interface;
//   - an inline object type on a property whose referenced schema differs in property names;
//   - any object schema in the document with no paired interface, except those on EXCLUDED_SCHEMAS.
// Property names only: nullability, value types and enum unions are not compared (E-T9.01).
//
// Run from anywhere:  node src/frontend/scripts/check-api-models.mjs
// Optional (used to prove the check against fixtures):  --models <api.models.ts>  --openapi <v1.json>

import { existsSync, readFileSync } from 'node:fs';
import { createRequire } from 'node:module';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const frontendRoot = resolve(dirname(fileURLToPath(import.meta.url)), '..');
const repoRoot = resolve(frontendRoot, '..', '..');

const args = process.argv.slice(2);
const argValue = (name) => {
  const i = args.indexOf(name);
  return i >= 0 ? args[i + 1] : undefined;
};
const modelsPath = resolve(argValue('--models') ?? join(frontendRoot, 'src/app/core/models/api.models.ts'));
const openApiPath = resolve(argValue('--openapi') ?? join(repoRoot, 'artifacts/openapi/v1.json'));

// Explicit alias map for the exceptions to "interface X <-> schema XDto or X" (TA-14).
// `pattern` pairs one interface with every schema whose name matches (generic instances).
const ALIASES = [
  { iface: 'Session', pattern: /^SignInResponse(Dto)?$/ },
  { iface: 'Page', pattern: /^PageDto.+$/ },
  { iface: 'AppendResponse', pattern: /^AppendResponse(Dto)?.+$/ },
];

// Named exclusions: schemas the document contains that the SPA does not mirror (framework schemas; Stretch schemas
// stay out until their task adds the interface, SAR-4-03).
const EXCLUDED_SCHEMAS = new Set(['ProblemDetails', 'HttpValidationProblemDetails']);

const failures = [];
const fail = (message) => failures.push(message);

let ts;
try {
  ts = createRequire(join(frontendRoot, 'package.json'))('typescript');
} catch {
  console.error('check-api-models: the typescript dev dependency is not installed (run npm ci --prefix src/frontend).');
  process.exit(1);
}

if (!existsSync(openApiPath)) {
  console.error(`check-api-models: ${openApiPath} not found. Run the T8.08 export first ("dotnet test ... --filter FullyQualifiedName~Contract.OpenApiExport").`);
  process.exit(1);
}
if (!existsSync(modelsPath)) {
  console.error(`check-api-models: ${modelsPath} not found.`);
  process.exit(1);
}

const document = JSON.parse(readFileSync(openApiPath, 'utf8'));
const schemas = document?.components?.schemas ?? {};

// ---- Read the interfaces -------------------------------------------------------------------------------------------

const program = ts.createProgram([modelsPath], { noEmit: true, strict: true, skipLibCheck: true, target: ts.ScriptTarget.ES2022 });
const checker = program.getTypeChecker();
const source = program.getSourceFile(modelsPath);

const interfaces = new Map(); // name -> { type, node }
ts.forEachChild(source, (node) => {
  if (ts.isInterfaceDeclaration(node) && node.modifiers?.some((m) => m.kind === ts.SyntaxKind.ExportKeyword)) {
    const symbol = checker.getSymbolAtLocation(node.name);
    interfaces.set(node.name.text, { type: checker.getDeclaredTypeOfSymbol(symbol), node });
  }
});

const propertyNames = (type) => checker.getPropertiesOfType(type).map((p) => p.getName());

/** The anonymous object type behind a property (through `| null`, arrays and `readonly` arrays), else undefined. */
function inlineObjectType(propertySymbol, location) {
  let type = checker.getTypeOfSymbolAtLocation(propertySymbol, location);
  type = checker.getNonNullableType(type);
  if (checker.isArrayType(type)) type = checker.getTypeArguments(type)[0];
  if (!type || !(type.flags & ts.TypeFlags.Object)) return undefined;
  const symbol = type.getSymbol();
  return symbol && symbol.getName() === '__type' && !checker.getIndexInfosOfType(type).length ? type : undefined;
}

// ---- Read the schemas ----------------------------------------------------------------------------------------------

const refName = (ref) => (typeof ref === 'string' ? ref.split('/').pop() : undefined);

/** The schema a property points at: its $ref, or the $ref of its array items / allOf / oneOf member; else the inline schema. */
function resolveSchema(property) {
  if (!property) return undefined;
  if (property.$ref) return schemas[refName(property.$ref)];
  if (property.items) return resolveSchema(property.items);
  for (const key of ['allOf', 'oneOf', 'anyOf']) {
    const member = property[key]?.find((m) => m.type !== 'null');
    if (member) return resolveSchema(member);
  }
  return property;
}

const schemaProperties = (schema) => {
  const names = new Set(Object.keys(schema?.properties ?? {}));
  for (const part of schema?.allOf ?? []) {
    for (const name of schemaProperties(resolveSchema(part))) names.add(name);
  }
  return [...names];
};

const isObjectSchema = (schema) =>
  schema && (schema.type === 'object' || schema.properties || schema.allOf) && !schema.enum;

function compare(label, tsNames, schemaNames) {
  const missing = schemaNames.filter((n) => !tsNames.includes(n));
  const extra = tsNames.filter((n) => !schemaNames.includes(n));
  if (missing.length) fail(`${label}: missing propert${missing.length > 1 ? 'ies' : 'y'} ${missing.join(', ')}`);
  if (extra.length) fail(`${label}: extra propert${extra.length > 1 ? 'ies' : 'y'} ${extra.join(', ')}`);
}

// ---- Pair and compare ----------------------------------------------------------------------------------------------

const pairedSchemas = new Set();
let pairs = 0;

function schemasFor(ifaceName) {
  const alias = ALIASES.find((a) => a.iface === ifaceName);
  if (alias) return Object.keys(schemas).filter((n) => alias.pattern.test(n));
  return [`${ifaceName}Dto`, ifaceName].filter((n) => n in schemas).slice(0, 1);
}

for (const [name, { type, node }] of interfaces) {
  const names = schemasFor(name);
  if (names.length === 0) continue; // request/query shapes with no schema in the document are not an error here

  const tsNames = propertyNames(type);
  for (const schemaName of names) {
    pairedSchemas.add(schemaName);
    pairs++;
    const schema = schemas[schemaName];
    compare(`${name} <-> ${schemaName}`, tsNames, schemaProperties(schema));

    // Inline object types on a property are compared with the schema that property references.
    for (const symbol of checker.getPropertiesOfType(type)) {
      const inline = inlineObjectType(symbol, node);
      if (!inline) continue;
      const target = resolveSchema(schema?.properties?.[symbol.getName()]);
      if (!target || !isObjectSchema(target)) continue;
      const targetName = Object.entries(schemas).find(([, s]) => s === target)?.[0];
      if (targetName) pairedSchemas.add(targetName);
      compare(`${name}.${symbol.getName()} <-> ${targetName ?? 'inline schema'}`, propertyNames(inline), schemaProperties(target));
    }
  }
}

// Every object schema needs a paired interface, unless it is on the named exclusion list (SAR-4-03).
for (const [schemaName, schema] of Object.entries(schemas)) {
  if (!isObjectSchema(schema) || EXCLUDED_SCHEMAS.has(schemaName) || pairedSchemas.has(schemaName)) continue;
  fail(`schema ${schemaName}: no paired interface in ${modelsPath.replace(`${frontendRoot}`, 'src/frontend')} (add one or list the schema in EXCLUDED_SCHEMAS with its reason)`);
}

if (failures.length) {
  console.error(`check-api-models: ${failures.length} contract mismatch(es):`);
  for (const f of failures) console.error(`  ${f}`);
  process.exit(1);
}
console.log(`check-api-models: ok (${pairs} interface/schema pair(s), ${Object.keys(schemas).length} schema(s) in the document)`);
