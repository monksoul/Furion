import { execFileSync } from 'node:child_process';
import { existsSync, mkdirSync, rmSync } from 'node:fs';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const root = resolve(dirname(fileURLToPath(import.meta.url)), '..');
const dist = join(root, 'dist');
const bin = (name) => join(root, 'node_modules', '.bin', process.platform === 'win32' ? name + '.cmd' : name);
const fallbackBin = (name) => join(root, '..', 'sandbox', 'node_modules', '.bin', process.platform === 'win32' ? name + '.cmd' : name);
const resolveBin = (name) => (existsSync(bin(name)) ? bin(name) : fallbackBin(name));
const run = (command, args) => execFileSync(command, args, { cwd: root, stdio: 'inherit', shell: process.platform === 'win32' });

rmSync(dist, { recursive: true, force: true });
mkdirSync(dist, { recursive: true });

const esbuild = resolveBin('esbuild');
const shared = ['src/index.ts', '--bundle', '--platform=browser', '--target=es2020', '--sourcemap'];
run(esbuild, [...shared, '--format=esm', '--outfile=dist/index.js']);
run(esbuild, [...shared, '--format=cjs', '--outfile=dist/index.cjs']);
run(esbuild, [...shared, '--format=iife', '--global-name=FurionPluginSDK', '--outfile=dist/furion-plugin-sdk.js']);
run(resolveBin('tsc'), ['-p', 'tsconfig.json']);
