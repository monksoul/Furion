import { spawn } from 'node:child_process';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const scriptDir = path.dirname(fileURLToPath(import.meta.url));
const sandboxRoot = path.resolve(scriptDir, '..');
const repoRoot = path.resolve(sandboxRoot, '..', '..');
const hostProject = path.join(repoRoot, 'backend', 'samples', 'Furion.Samples.Host');

const port = process.env.FURION_HOST_PORT ?? '5120';
const prefix = normalizePrefix(process.env.FURION_PREFIX ?? '/furion');
const hostUrl = (process.env.FURION_HOST_URL ?? `http://127.0.0.1:${port}`).replace(/\/+$/, '');
const configuration = process.env.FURION_HOST_CONFIGURATION ?? 'Debug';
const tfm = process.env.FURION_HOST_TFM ?? 'net11.0';
const dataDir = path.resolve(
  process.env.FURION_REAL_HOST_DATA_DIR ?? path.join(os.tmpdir(), 'furion-real-host', `data-${port}`),
);
const installDir = path.join(dataDir, 'plugins');
const hostDll = path.join(hostProject, 'bin', configuration, tfm, 'Furion.Samples.Host.dll');
const readinessUrl = hostUrl + prefix + '/zh-CN/login/';
const identityDataDir = path.join(dataDir, 'furion-identity');
const initialAdminPath = path.join(identityDataDir, 'initial-admin.json');
const adminCopyPath = path.join(dataDir, 'real-host-admin.json');
const statePath = path.join(dataDir, 'real-host-state.json');

if (process.argv.includes('--help') || process.argv.includes('-h')) {
  console.log(
    'node scripts/real-host-start.mjs  —  启动示例宿主并等待控制台就绪 (env: FURION_HOST_PORT/FURION_PREFIX/FURION_REAL_HOST_DATA_DIR)',
  );
  process.exit(0);
}

function normalizePrefix(value) {
  const trimmed = value.trim();
  if (trimmed.length === 0) return '/furion';
  const withLeading = trimmed.startsWith('/') ? trimmed : '/' + trimmed;
  return withLeading.replace(/\/+$/, '') || '/furion';
}

if (!fs.existsSync(hostDll)) {
  console.error(
    'REAL_HOST_BUILD_MISSING: ' +
      hostDll +
      '\n先构建示例宿主：dotnet build backend/samples/Furion.Samples.Host -c ' +
      configuration,
  );
  process.exit(2);
}

async function existingHostRunning() {
  try {
    const response = await fetch(hostUrl + prefix + '/auth/providers', { signal: AbortSignal.timeout(1500) });
    return response.ok || response.status === 401 || response.status === 404;
  } catch {
    return false;
  }
}

if (await existingHostRunning()) {
  console.error(
    'REAL_HOST_PORT_IN_USE: ' +
      hostUrl +
      prefix +
      ' 已有宿主响应；' +
      '\nPlaywright 的 reuseExistingServer 会直接复用；手工运行前请先停掉旧宿主（或改用其他 FURION_HOST_PORT）。',
  );
  process.exit(2);
}

if (process.env.FURION_REAL_HOST_KEEP_DATA !== '1') {
  fs.rmSync(dataDir, { recursive: true, force: true });
}
fs.mkdirSync(dataDir, { recursive: true });

const env = {
  ...process.env,
  ASPNETCORE_ENVIRONMENT: process.env.FURION_HOST_ENVIRONMENT ?? 'Development',
  ASPNETCORE_URLS: hostUrl,
  Furion__RoutePrefix: prefix,
  Furion__PluginHost__DataDirectory: dataDir,
  Furion__PluginHost__InstallDirectory: installDir,
};
if (process.env.FURION_TRUST_POLICY) {
  env.Furion__PluginHost__PackageTrustPolicy = process.env.FURION_TRUST_POLICY;
}

console.log(`REAL_HOST_STARTING url=${hostUrl} prefix=${prefix} dataDir=${dataDir} env=${env.ASPNETCORE_ENVIRONMENT}`);

const child = spawn('dotnet', [hostDll], {
  cwd: hostProject,
  env,
  stdio: ['ignore', 'pipe', 'pipe'],
});

const tail = [];
function forward(stream, target) {
  let buffer = '';
  stream.setEncoding('utf8');
  stream.on('data', (chunk) => {
    buffer += chunk;
    const lines = buffer.split(/\r?\n/);
    buffer = lines.pop() ?? '';
    for (const line of lines) {
      target.write(line + '\n');
      tail.push(line);
      if (tail.length > 80) tail.shift();
    }
  });
}
forward(child.stdout, process.stdout);
forward(child.stderr, process.stderr);

let exited = false;
child.on('exit', (code, signal) => {
  exited = true;
  console.error(`REAL_HOST_EXITED code=${code} signal=${signal}`);
});

function shutdown(reason) {
  if (exited) return;
  console.log('REAL_HOST_STOPPING reason=' + reason);
  try {
    child.kill();
  } catch {
    /* 进程正在退出 */
  }
  setTimeout(() => {
    if (exited) return;
    try {
      const killer = spawn('taskkill', ['/pid', String(child.pid), '/T', '/F'], { stdio: 'ignore' });
      killer.unref();
    } catch {
      /* 平台无 taskkill 时忽略 */
    }
  }, 5000).unref();
  setTimeout(() => process.exit(0), 5500).unref();
}
process.on('SIGINT', () => shutdown('SIGINT'));
process.on('SIGTERM', () => shutdown('SIGTERM'));
process.on('SIGHUP', () => shutdown('SIGHUP'));

async function waitForReady(timeoutMs = 120_000) {
  const deadline = Date.now() + timeoutMs;
  while (Date.now() < deadline) {
    if (exited) throw new Error('宿主进程提前退出');
    try {
      const response = await fetch(readinessUrl, { redirect: 'manual' });
      if (response.ok) return;
    } catch {
      /* 尚未监听，继续等 */
    }
    await new Promise((resolve) => setTimeout(resolve, 500));
  }
  throw new Error('等待控制台就绪超时：' + readinessUrl);
}

try {
  await waitForReady();
  const credentialDeadline = Date.now() + 10_000;
  while (!fs.existsSync(initialAdminPath) && Date.now() < credentialDeadline) {
    await new Promise((resolve) => setTimeout(resolve, 200));
  }
  if (fs.existsSync(initialAdminPath)) {
    fs.copyFileSync(initialAdminPath, adminCopyPath);
  }

  const state = {
    url: hostUrl,
    prefix,
    port: Number(port),
    dataDir,
    installDir,
    identityDataDir,
    initialAdminPath: fs.existsSync(adminCopyPath)
      ? adminCopyPath
      : fs.existsSync(initialAdminPath)
        ? initialAdminPath
        : null,
    trustPolicy: process.env.FURION_TRUST_POLICY ?? null,
    environment: env.ASPNETCORE_ENVIRONMENT,
    pid: child.pid,
    startedAt: new Date().toISOString(),
  };
  fs.writeFileSync(statePath, JSON.stringify(state, null, 2), 'utf8');
  console.log(
    `REAL_HOST_READY url=${hostUrl} prefix=${prefix} state=${statePath} initialAdmin=${state.initialAdminPath ?? '<none>'}`,
  );
} catch (error) {
  console.error('REAL_HOST_START_FAILED: ' + (error instanceof Error ? error.message : String(error)));
  console.error(tail.slice(-40).join('\n'));
  try {
    child.kill();
  } catch {
    /* ignore */
  }
  process.exit(1);
}
