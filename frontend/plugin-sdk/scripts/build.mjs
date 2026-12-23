import { execFileSync } from 'node:child_process';
import { existsSync, mkdirSync, rmSync } from 'node:fs';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const root = resolve(dirname(fileURLToPath(import.meta.url)), '..');
const dist = join(root, 'dist');
const resolveEntry = (name, entry) => {
  const resolved = [
    join(root, 'node_modules', name, entry),
    join(root, '..', 'sandbox', 'node_modules', name, entry)
  ].find(existsSync);
  if (resolved === undefined) {
    throw new Error(`Cannot resolve ${name} CLI entry from plugin-sdk or sandbox node_modules.`);
  }
  return resolved;
};
const run = (entry, args) => execFileSync(process.execPath, [entry, ...args], { cwd: root, stdio: 'inherit' });

rmSync(dist, { recursive: true, force: true });
mkdirSync(dist, { recursive: true });

const esbuild = resolveEntry('esbuild', 'bin/esbuild');
const shared = ['src/index.ts', '--bundle', '--platform=browser', '--target=es2020', '--sourcemap'];
run(esbuild, [...shared, '--format=esm', '--outfile=dist/index.js']);
run(esbuild, [...shared, '--format=cjs', '--outfile=dist/index.cjs']);
run(esbuild, [...shared, '--format=iife', '--global-name=FurionPluginSDK', '--outfile=dist/furion-plugin-sdk.js']);
run(resolveEntry('typescript', 'bin/tsc'), ['-p', 'tsconfig.json']);
