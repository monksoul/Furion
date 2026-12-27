import fs from 'node:fs';
import path from 'node:path';
import crypto from 'node:crypto';
import { fileURLToPath } from 'node:url';

const projectRoot = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const repoRoot = path.resolve(projectRoot, '..', '..');
const out = path.join(projectRoot, 'out');
const defaultTarget = path.join(repoRoot, 'backend', 'plugins', 'Furion.Sandbox', 'Furion.Sandbox', 'wwwroot');
const args = process.argv.slice(2);
const verify = args.includes('--verify');
const targetIndex = args.indexOf('--target');
const targetArgument = targetIndex >= 0 ? args[targetIndex + 1] : undefined;
const target =
  targetIndex >= 0 && targetArgument !== undefined && !targetArgument.startsWith('--')
    ? path.resolve(targetArgument)
    : defaultTarget;
const projectLabel = path.relative(repoRoot, projectRoot).replaceAll('\\', '/');

function fail(message) {
  console.error('WWWROOT_DEPLOY_FAIL ' + message);
  process.exit(1);
}

if (targetIndex >= 0 && !verify) fail('--target is only supported with --verify.');
if (targetIndex >= 0 && (targetArgument === undefined || targetArgument.startsWith('--'))) {
  fail('--target requires a directory argument.');
}

function walk(directory, prefix = '') {
  const files = [];
  for (const entry of fs.readdirSync(directory, { withFileTypes: true })) {
    const relative = prefix.length === 0 ? entry.name : prefix + '/' + entry.name;
    const full = path.join(directory, entry.name);
    if (entry.isDirectory()) files.push(...walk(full, relative));
    else files.push(relative);
  }
  return files.sort();
}

function hash(file) {
  return crypto.createHash('sha256').update(fs.readFileSync(file)).digest('hex');
}

function requireOutput() {
  if (!fs.existsSync(out)) fail('out/ is missing; run pnpm build first.');
  const required = [
    'index.html',
    'locale-redirect.js',
    'zh-CN/overview/index.html',
    'en/overview/index.html',
    '404.html',
  ];
  for (const file of required) {
    if (!fs.existsSync(path.join(out, file))) fail('required export file is missing: ' + file);
  }
}

if (verify) {
  requireOutput();
  if (!fs.existsSync(target)) {
    console.log(
      'WWWROOT_VERIFY_JSON ' +
        JSON.stringify({
          status: 'mismatch',
          project: projectLabel,
          distRoot: path.relative(repoRoot, out).replaceAll('\\', '/'),
          missing: ['<target missing>'],
          extra: [],
          hashMismatch: [],
          files: [],
        }),
    );
    process.exit(2);
  }
  const distFiles = walk(out);
  const targetFiles = walk(target);
  const distSet = new Set(distFiles);
  const targetSet = new Set(targetFiles);
  const missing = distFiles.filter((file) => !targetSet.has(file));
  const extra = targetFiles.filter((file) => !distSet.has(file));
  const hashMismatch = distFiles.filter(
    (file) => targetSet.has(file) && hash(path.join(out, file)) !== hash(path.join(target, file)),
  );
  const status = missing.length === 0 && extra.length === 0 && hashMismatch.length === 0 ? 'match' : 'mismatch';
  console.log(
    'WWWROOT_VERIFY_JSON ' +
      JSON.stringify({
        status,
        project: projectLabel,
        distRoot: path.relative(repoRoot, out).replaceAll('\\', '/'),
        target: path.relative(repoRoot, target).replaceAll('\\', '/'),
        missing,
        extra,
        hashMismatch,
        files: distFiles.map((file) => ({
          path: file,
          bytes: fs.statSync(path.join(out, file)).size,
          sha256: hash(path.join(out, file)),
          source: projectLabel,
        })),
      }),
  );
  process.exit(status === 'match' ? 0 : 2);
}

requireOutput();
fs.rmSync(target, { recursive: true, force: true });
fs.mkdirSync(target, { recursive: true });
fs.cpSync(out, target, { recursive: true });
for (const file of walk(target)) {
  if (file.endsWith('.map')) fail('source map found in deployed output: ' + file);
}
console.log('WWWROOT_DEPLOY_OK ' + path.relative(repoRoot, target).replaceAll('\\', '/'));
