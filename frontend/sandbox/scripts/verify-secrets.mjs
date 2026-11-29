import { existsSync, readdirSync, readFileSync } from 'node:fs';
import { dirname, extname, join, relative, resolve, sep } from 'node:path';
import { fileURLToPath } from 'node:url';

/**
 * 产物与源码的密钥扫描门禁
 *
 * 扫描范围（目录不存在时自动跳过）：
 * - src：源码，检查全部规则（凭据 + 内网地址 + 硬编码插件标识）；
 * - messages：界面文案表，允许出现示例地址，但不允许出现凭据、内网地址或硬编码插件标识；
 * - scripts：构建/校验脚本，只检查凭据类高危模式（脚本里用 localhost 举例是正常用法）；
 * - out：构建产物，只检查私钥/令牌类高危模式。产物里允许出现 data:/相对路径与
 *   localhost 这类运行期字符串，不能按源码标准误报；但私钥、云密钥、JWT 一旦被打进
 *   产物就必须让门禁失败。
 *
 * 输出：全部通过时打印 VERIFY_SECRETS_OK 并以 0 退出；发现命中时打印
 * VERIFY_SECRETS_FAIL 与「文件:行 规则名」（不回显命中的密文本身）并以 1 退出。
 */

const root = resolve(dirname(fileURLToPath(import.meta.url)), '..');

/** 参与扫描的目录；目录不存在时跳过（例如尚未构建时的 out）。 */
const scanRoots = ['src', 'scripts', 'out', 'messages'].filter((dir) => existsSync(join(root, dir)));

/** 参与扫描的文本扩展名。 */
const allowed = new Set(['.ts', '.tsx', '.mjs', '.js', '.json', '.css', '.html', '.md', '.yml', '.yaml']);

/** 递归扫描时跳过的目录：第三方依赖与测试/构建临时目录不属于源码范围。 */
const skippedDirs = new Set(['node_modules', '.next', 'out', 'test-results', 'playwright-report', '.git']);

/** 凭据类高危模式：任何扫描范围都检查。 */
const severePatterns = [
  ['private-key', /-----BEGIN [A-Z ]*PRIVATE KEY-----/],
  ['aws-access-key', /AKIA[0-9A-Z]{16}/],
  ['github-token', /ghp_[A-Za-z0-9]{36}/],
  ['openai-key', /sk-[A-Za-z0-9]{32,}/],
  ['bearer-token', /Bearer\s+[A-Za-z0-9._-]{20,}/],
  ['jwt', /eyJ[A-Za-z0-9_-]{20,}\.[A-Za-z0-9_-]{20,}\.[A-Za-z0-9_-]{10,}/]
];

/**
 * 内网地址与硬编码插件标识：只检查 src 与 messages
 *
 * 这两类命中在构建产物里是运行期字符串（允许），在文档/脚本里是示例（允许），
 * 只有源码与文案表里出现才说明把环境相关值写死了。
 */
const scopedPatterns = [
  // 只匹配引号内的字符串字面量：注释/文档里用插件标识举例不算硬编码。
  ['hardcoded-provider-id', /['"]furion-identity(?:['"]|\.)/],
  ['localhost', /localhost/i],
  ['loopback-address', /127\.0\.0\.1/],
  ['private-address-10', /\b10\.\d{1,3}\.\d{1,3}\.\d{1,3}\b/],
  ['private-address-192-168', /\b192\.168\.\d{1,3}\.\d{1,3}\b/]
];

/** 只对源码与文案表应用内网地址/硬编码规则。 */
const scopedRoots = new Set(['src', 'messages']);

/** 递归列出目录下的普通文件；跳过依赖与临时目录。 */
function walk(directory) {
  return readdirSync(directory, { withFileTypes: true }).flatMap((entry) => {
    if (entry.isDirectory()) {
      return skippedDirs.has(entry.name) ? [] : walk(join(directory, entry.name));
    }
    return entry.isFile() ? [join(directory, entry.name)] : [];
  });
}

const findings = [];
let scanned = 0;

for (const name of scanRoots) {
  const ruleSet = scopedRoots.has(name) ? [...severePatterns, ...scopedPatterns] : severePatterns;
  for (const file of walk(join(root, name))) {
    if (file.endsWith('pnpm-lock.yaml') || !allowed.has(extname(file).toLowerCase())) continue;
    scanned += 1;
    const displayPath = relative(root, file).split(sep).join('/');
    const lines = readFileSync(file, 'utf8').split(/\r?\n/);
    lines.forEach((line, index) => {
      for (const [kind, pattern] of ruleSet) {
        // 只记录位置与规则名，不把命中的密文写进日志。
        if (pattern.test(line)) findings.push(displayPath + ':' + (index + 1) + ' ' + kind);
      }
    });
  }
}

if (findings.length > 0) {
  console.error('VERIFY_SECRETS_FAIL\n' + findings.slice(0, 20).join('\n'));
  process.exit(1);
}

console.log('VERIFY_SECRETS_OK scanned=' + scanned + ' roots=' + scanRoots.join(','));
