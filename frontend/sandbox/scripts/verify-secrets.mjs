import { existsSync, readdirSync, readFileSync } from 'node:fs';
import { dirname, extname, join, relative, resolve, sep } from 'node:path';
import { fileURLToPath } from 'node:url';

/**
 * 源码与产物的密钥扫描门禁
 *
 * src 与 messages 查全部规则，scripts 与 out 只查高危密钥
 * 命中时打印文件、行号与规则名，不回显密文
 */

const root = resolve(dirname(fileURLToPath(import.meta.url)), '..');

/** 参与扫描的目录，不存在时跳过 */
const scanRoots = ['src', 'scripts', 'out', 'messages'].filter((dir) => existsSync(join(root, dir)));

/** 参与扫描的文本扩展名 */
const allowed = new Set(['.ts', '.tsx', '.mjs', '.js', '.json', '.css', '.html', '.md', '.yml', '.yaml']);

/** 递归扫描时跳过的目录 */
const skippedDirs = new Set(['node_modules', '.next', 'out', 'test-results', 'playwright-report', '.git']);

/** 凭据类高危模式，所有范围都查 */
const severePatterns = [
  ['private-key', /-----BEGIN [A-Z ]*PRIVATE KEY-----/],
  ['aws-access-key', /AKIA[0-9A-Z]{16}/],
  ['github-token', /ghp_[A-Za-z0-9]{36}/],
  ['openai-key', /sk-[A-Za-z0-9]{32,}/],
  ['bearer-token', /Bearer\s+[A-Za-z0-9._-]{20,}/],
  ['jwt', /eyJ[A-Za-z0-9_-]{20,}\.[A-Za-z0-9_-]{20,}\.[A-Za-z0-9_-]{10,}/]
];

/** 内网地址与硬编码插件标识，只检查 src 与 messages */
const scopedPatterns = [
  // 只匹配引号内的字符串字面量
  ['hardcoded-provider-id', /['"]furion-identity(?:['"]|\.)/],
  ['localhost', /localhost/i],
  ['loopback-address', /127\.0\.0\.1/],
  ['private-address-10', /\b10\.\d{1,3}\.\d{1,3}\.\d{1,3}\b/],
  ['private-address-192-168', /\b192\.168\.\d{1,3}\.\d{1,3}\b/]
];

/** 应用内网地址与硬编码规则的范围 */
const scopedRoots = new Set(['src', 'messages']);

/** 递归列出目录下的普通文件，跳过依赖与临时目录 */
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
        // 只记录位置与规则名，不写密文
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
