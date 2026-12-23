import { existsSync, readFileSync, readdirSync } from 'node:fs';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const root = resolve(dirname(fileURLToPath(import.meta.url)), '..');
const required = [
  'package.json',
  'next.config.mjs',
  'babel.config.js',
  'postcss.config.js',
  'tsconfig.json',
  'public/index.html',
  'public/locale-redirect.js',
  'messages/zh-CN.json',
  'messages/en.json',
  'src/app/[locale]/layout.tsx',
  'src/app/[locale]/(auth)/login/page.tsx',
  'src/app/[locale]/(auth)/login-callback/page.tsx',
  'src/app/[locale]/(auth)/setup/page.tsx',
  'src/app/global-not-found.tsx',
  'e2e/console.spec.ts',
  'e2e/errors.spec.ts',
  'e2e/support/fixtures.ts',
  'e2e/support/static-server.mjs',
  'scripts/postbuild.mjs',
  'scripts/verify-comments.mjs',
  'scripts/deploy-wwwroot.mjs',
];

const removed = ['src/components/plugins/InstallView.tsx', 'src/components/plugins/UpgradeView.tsx'];

const constants = readFileSync(join(root, 'src/lib/constants.ts'), 'utf8');
const workspaces = constants.match(/export const WORKSPACES = \[([^\]]*)\]/)?.[1];
if (workspaces === undefined) {
  console.error('VERIFY_STRUCTURE_FAIL workspaces-declaration');
  process.exit(1);
}

const workspaceIds = [...workspaces.matchAll(/'([^']+)'/g)].map((match) => match[1]);
if (workspaceIds.length === 0) {
  console.error('VERIFY_STRUCTURE_FAIL workspaces-empty');
  process.exit(1);
}

const workspacePages = workspaceIds.map((id) => `src/app/[locale]/(console)/${id}/page.tsx`);
const missing = [...required, ...workspacePages].filter((path) => !existsSync(join(root, path)));
if (missing.length > 0) {
  console.error('VERIFY_STRUCTURE_FAIL missing=' + missing.join(','));
  process.exit(1);
}

const consoleEntries = readdirSync(join(root, 'src/app/[locale]/(console)'), { withFileTypes: true })
  .filter((entry) => entry.isDirectory())
  .map((entry) => entry.name);
const undeclared = consoleEntries.filter((name) => !workspaceIds.includes(name));
if (undeclared.length > 0) {
  console.error('VERIFY_STRUCTURE_FAIL undeclared-workspaces=' + undeclared.join(','));
  process.exit(1);
}

const resurrected = removed.filter((path) => existsSync(join(root, path)));
if (resurrected.length > 0) {
  console.error('VERIFY_STRUCTURE_FAIL removed-files=' + resurrected.join(','));
  process.exit(1);
}

const support = readdirSync(join(root, 'e2e/support'));
const unexpected = support.filter((name) => name.endsWith('.png') || /-(probe|check|debug)\b/.test(name));
if (unexpected.length > 0) {
  console.error('VERIFY_STRUCTURE_FAIL temporary-e2e=' + unexpected.join(','));
  process.exit(1);
}

for (const locale of ['zh-CN', 'en']) {
  try {
    JSON.parse(readFileSync(join(root, 'messages', locale + '.json'), 'utf8'));
  } catch {
    console.error('VERIFY_STRUCTURE_FAIL invalid-messages=' + locale);
    process.exit(1);
  }
}

console.log(
  'VERIFY_STRUCTURE_OK required=' +
    (required.length + workspacePages.length) +
    ' workspaces=' +
    workspaceIds.length +
    ' messages=2',
);
