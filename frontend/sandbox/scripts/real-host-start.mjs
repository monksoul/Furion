// 真实宿主启动辅助：为 Playwright real-host 用例拉起示例宿主。
//
// 只允许必要的 dotnet 运行，不构建；宿主必须先按文档构建好：
//   dotnet build backend/samples/Furion.Samples.Host -c Debug
//
// 每次启动都在临时目录里准备隔离的数据目录与插件安装目录，
// 既不写仓库内 backend/samples/Furion.Samples.Host/furion-data，
// 也保证每个用例批次拿到全新种子管理员与干净的生命周期状态。
// 启动成功后写 <dataDir>/real-host-state.json，供 fixtures 读取初始管理员凭据。
//
// 用法：
//   node scripts/real-host-start.mjs
//   FURION_HOST_PORT=5121 FURION_PREFIX=/admin node scripts/real-host-start.mjs
//
// 环境变量：
//   FURION_HOST_URL            覆盖宿主地址（默认由端口拼出 http://127.0.0.1:<port>）
//   FURION_HOST_PORT           宿主端口，默认 5120
//   FURION_PREFIX              路由前缀，默认 /furion
//   FURION_REAL_HOST_DATA_DIR  数据目录，默认 <tmp>/furion-real-host/data-<port>
//   FURION_HOST_CONFIGURATION  构建配置，默认 Debug
//   FURION_HOST_TFM            目标框架，默认 net11.0
//   FURION_TRUST_POLICY        设置 Furion:PluginHost:PackageTrustPolicy（Strict 用于信任确认专项）
//   FURION_REAL_HOST_KEEP_DATA 设为 1 时保留现有数据目录（默认每次清空）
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
  process.env.FURION_REAL_HOST_DATA_DIR ?? path.join(os.tmpdir(), 'furion-real-host', `data-${port}`)
);
const installDir = path.join(dataDir, 'plugins');
const hostDll = path.join(hostProject, 'bin', configuration, tfm, 'Furion.Samples.Host.dll');
const readinessUrl = hostUrl + prefix + '/zh-CN/login/';
const identityDataDir = path.join(dataDir, 'furion-identity');
const initialAdminPath = path.join(identityDataDir, 'initial-admin.json');
// 身份插件会在初始管理员首次登录成功后删除 initial-admin.json；
// 启动时先留一份副本，让同一次 e2e 的后续登录仍能读到种子口令。
const adminCopyPath = path.join(dataDir, 'real-host-admin.json');
const statePath = path.join(dataDir, 'real-host-state.json');

if (process.argv.includes('--help') || process.argv.includes('-h')) {
  console.log('node scripts/real-host-start.mjs  —  启动示例宿主并等待控制台就绪 (env: FURION_HOST_PORT/FURION_PREFIX/FURION_REAL_HOST_DATA_DIR)');
  process.exit(0);
}

/** 把前缀规范为前后都带斜杠之前的形式。 */
function normalizePrefix(value) {
  const trimmed = value.trim();
  if (trimmed.length === 0) return '/furion';
  const withLeading = trimmed.startsWith('/') ? trimmed : '/' + trimmed;
  return withLeading.replace(/\/+$/, '') || '/furion';
}

if (!fs.existsSync(hostDll)) {
  console.error(
    'REAL_HOST_BUILD_MISSING: ' + hostDll +
    '\n先构建示例宿主：dotnet build backend/samples/Furion.Samples.Host -c ' + configuration
  );
  process.exit(2);
}

// 端口上已经有宿主响应时先停手：清空数据目录会破坏正在运行的宿主。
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
    'REAL_HOST_PORT_IN_USE: ' + hostUrl + prefix + ' 已有宿主响应；' +
    '\nPlaywright 的 reuseExistingServer 会直接复用；手工运行前请先停掉旧宿主（或改用其他 FURION_HOST_PORT）。'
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
  Furion__PluginHost__InstallDirectory: installDir
};
if (process.env.FURION_TRUST_POLICY) {
  env.Furion__PluginHost__PackageTrustPolicy = process.env.FURION_TRUST_POLICY;
}

console.log(`REAL_HOST_STARTING url=${hostUrl} prefix=${prefix} dataDir=${dataDir} env=${env.ASPNETCORE_ENVIRONMENT}`);

const child = spawn('dotnet', [hostDll], {
  cwd: hostProject,
  env,
  stdio: ['ignore', 'pipe', 'pipe']
});

/** 环形缓冲，启动失败时打印尾部日志。 */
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

/** 进程退出时尽量带走宿主进程，避免残留端口占用。 */
function shutdown(reason) {
  if (exited) return;
  console.log('REAL_HOST_STOPPING reason=' + reason);
  try {
    child.kill();
  } catch {
    /* 已在退出过程中 */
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

/** 轮询等待控制台登录页可访问。 */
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
  // 初始管理员凭据文件由身份插件在启动期写出；就绪后最多再等 10 秒。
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
      : (fs.existsSync(initialAdminPath) ? initialAdminPath : null),
    trustPolicy: process.env.FURION_TRUST_POLICY ?? null,
    environment: env.ASPNETCORE_ENVIRONMENT,
    pid: child.pid,
    startedAt: new Date().toISOString()
  };
  fs.writeFileSync(statePath, JSON.stringify(state, null, 2), 'utf8');
  console.log(`REAL_HOST_READY url=${hostUrl} prefix=${prefix} state=${statePath} initialAdmin=${state.initialAdminPath ?? '<none>'}`);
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
