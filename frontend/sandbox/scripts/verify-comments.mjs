import { readdirSync, readFileSync } from 'node:fs';
import { dirname, join, relative, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const root = resolve(dirname(fileURLToPath(import.meta.url)), '..');
const sourceRoot = join(root, 'src');

// 注释里禁止出现的过程与理由连接词；工作流、正则与兼容绕过的短原因不受此限。
const FORBIDDEN = /避免|为了|因为|所以|因此|以便|从而|使得|防止|以免|之所以|由于|于是|以前|原本|改成|修复了|新增了/;
const IGNORE = 'furion-comment-ignore:';

function walk(directory) {
  const files = [];
  for (const entry of readdirSync(directory, { withFileTypes: true })) {
    const full = join(directory, entry.name);
    if (entry.isDirectory()) files.push(...walk(full));
    else if (entry.name.endsWith('.ts') || entry.name.endsWith('.tsx')) files.push(full);
  }
  return files;
}

function isCommentLine(line) {
  return /^\s*(\/\/|\/\*|\*)/.test(line);
}

function previousMeaningfulLine(lines, index) {
  let cursor = index - 1;
  while (cursor >= 0 && lines[cursor].trim().length === 0) cursor -= 1;
  return cursor >= 0 ? lines[cursor].trim() : '';
}

const failures = [];
let exportCount = 0;
let propsInterfaceCount = 0;

for (const file of walk(sourceRoot)) {
  const name = relative(root, file).replaceAll('\\', '/');
  const lines = readFileSync(file, 'utf8').split('\n');
  lines.forEach((line, index) => {
    if (isCommentLine(line) && FORBIDDEN.test(line) && !line.includes(IGNORE)) {
      failures.push(name + ':' + (index + 1) + ' 注释含过程或理由连接词');
    }
  });

  let propsInterfaceDepth = 0;
  lines.forEach((line, index) => {
    if (/^export (default )?(async )?function \w+/.test(line) || /^export const \w+ = (memo|forwardRef|dynamic)\(/.test(line)) {
      exportCount += 1;
      if (!previousMeaningfulLine(lines, index).endsWith('*/')) {
        failures.push(name + ':' + (index + 1) + ' 导出的组件或函数缺少 JSDoc');
      }
    }

    if (propsInterfaceDepth === 0 && /^(export )?interface \w+Props\b/.test(line)) {
      propsInterfaceCount += 1;
      const open = line.indexOf('{');
      if (open >= 0) propsInterfaceDepth = 1;
      return;
    }
    if (propsInterfaceDepth > 0) {
      if (/^\s{2}\w+\??:/.test(line) && !previousMeaningfulLine(lines, index).endsWith('*/')) {
        failures.push(name + ':' + (index + 1) + ' props 字段缺少注释');
      }
      propsInterfaceDepth += (line.match(/{/g) ?? []).length;
      propsInterfaceDepth -= (line.match(/}/g) ?? []).length;
    }
  });
}

if (failures.length > 0) {
  console.error('VERIFY_COMMENTS_FAIL count=' + failures.length);
  for (const failure of failures.slice(0, 40)) console.error('  ' + failure);
  process.exit(1);
}

console.log('VERIFY_COMMENTS_OK exports=' + exportCount + ' propsInterfaces=' + propsInterfaceCount);
