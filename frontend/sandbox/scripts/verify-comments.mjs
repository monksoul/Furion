import { readdirSync, readFileSync } from 'node:fs';
import { dirname, join, relative, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import ts from 'typescript';

const root = resolve(dirname(fileURLToPath(import.meta.url)), '..');
const sourceRoot = join(root, 'src');
const commentFreeDirs = ['scripts', 'tests', 'e2e'];
const FORBIDDEN =
  /避免|为了|因为|所以|因此|以便|从而|使得|防止|以免|之所以|由于|于是|以前|原本|改成|修复了|新增了|设计|过程|思路|方案|演变|修复|历史|之前|原来|不再|改为|调整|新增|兼容|目的|说明|表示|意味着|注意|通过|采用|用于|负责|问题|架构|背景|保证|确保|解决|缺陷/;
const FORBIDDEN_PUNCTUATION = /[:：;；]/;
const MAX_COMMENT_LINE = 50;
const SKIP = new Set(['src/astryx-themes.ts']);
const SKIP_DIRS = ['src/vendor/'];
const IGNORE = 'furion-comment-ignore:';

function walk(directory, extensions) {
  const files = [];
  for (const entry of readdirSync(directory, { withFileTypes: true })) {
    const full = join(directory, entry.name);
    if (entry.isDirectory()) files.push(...walk(full, extensions));
    else if (extensions.some((extension) => full.endsWith(extension))) files.push(full);
  }
  return files;
}

function previousMeaningfulLine(lines, index) {
  let cursor = index - 1;
  while (cursor >= 0 && lines[cursor].trim().length === 0) cursor -= 1;
  return cursor >= 0 ? lines[cursor].trim() : '';
}

function commentLineText(line) {
  return line
    .replace(/^\s*(\/\*\*|\/\*|\*|\/\/)/, '')
    .replace(/\*\/\s*$/, '')
    .trim();
}

function collectRanges(file, text) {
  const scriptKind = file.endsWith('.tsx')
    ? ts.ScriptKind.TSX
    : file.endsWith('.mjs') || file.endsWith('.js')
      ? ts.ScriptKind.JS
      : ts.ScriptKind.TS;
  const sourceFile = ts.createSourceFile(file, text, ts.ScriptTarget.Latest, true, scriptKind);
  const found = [];
  const add = (ranges) => {
    if (ranges) for (const range of ranges) found.push({ start: range.pos, end: range.end });
  };
  add(ts.getLeadingCommentRanges(text, 0));
  const visit = (node) => {
    add(ts.getLeadingCommentRanges(text, node.getFullStart()));
    add(ts.getTrailingCommentRanges(text, node.end));
    ts.forEachChild(node, visit);
  };
  visit(sourceFile);
  const unique = new Map();
  for (const range of found) unique.set(range.start + ':' + range.end, range);
  return { sourceFile, ranges: [...unique.values()] };
}

function rawFor(text, range) {
  return text.slice(range.start, range.end);
}

function checkBlankLines(name, source, failures) {
  if (/\n[ \t]*\n[ \t]*\n/.test(source)) failures.push(name + ' 不允许连续空行');
  if (/\{\r?\n[ \t]*\r?\n/.test(source) || /\r?\n[ \t]*\r?\n[ \t]*\}/.test(source))
    failures.push(name + ' 代码块首尾不允许空行');
}

const failures = [];
let exportCount = 0;
let propsInterfaceCount = 0;

for (const directory of commentFreeDirs) {
  for (const file of walk(join(root, directory), ['.ts', '.tsx', '.mjs', '.js'])) {
    const name = relative(root, file).replaceAll('\\', '/');
    const source = readFileSync(file, 'utf8');
    checkBlankLines(name, source, failures);
    const { sourceFile, ranges } = collectRanges(file, source);
    for (const range of ranges) {
      const line = sourceFile.getLineAndCharacterOfPosition(range.start).line + 1;
      failures.push(name + ':' + line + ' 该目录不允许写注释');
    }
  }
}

for (const file of walk(sourceRoot, ['.ts', '.tsx'])) {
  const name = relative(root, file).replaceAll('\\', '/');
  if (SKIP.has(name) || SKIP_DIRS.some((prefix) => name.startsWith(prefix))) continue;
  const source = readFileSync(file, 'utf8');
  checkBlankLines(name, source, failures);
  const lines = source.split('\n');
  const { sourceFile, ranges } = collectRanges(file, source);
  const bodyRanges = [];
  const visit = (node) => {
    if (ts.isFunctionLike(node) && node.body && ts.isBlock(node.body)) {
      bodyRanges.push([node.body.getStart(sourceFile), node.body.end]);
    }
    ts.forEachChild(node, visit);
  };
  visit(sourceFile);

  lines.forEach((line, index) => {
    if (/^\s*\{\s*\}\s*$/.test(line)) {
      failures.push(name + ':' + (index + 1) + ' 不允许保留空 JSX 表达式');
    }
  });

  for (const range of ranges) {
    const raw = rawFor(source, range);
    const startLine = sourceFile.getLineAndCharacterOfPosition(range.start).line + 1;
    const endLine = sourceFile.getLineAndCharacterOfPosition(range.end).line + 1;
    if (bodyRanges.some(([bodyStart, bodyEnd]) => range.start >= bodyStart && range.end <= bodyEnd)) {
      failures.push(name + ':' + startLine + ' 函数内部不允许写注释');
    }
    if (raw.includes(IGNORE)) continue;
    const licence = raw.startsWith('//') && (raw.includes('版权归') || raw.includes('LICENSE'));
    if (!licence && !raw.startsWith('/**')) {
      failures.push(name + ':' + startLine + ' 只允许函数声明注释和许可注释');
    }
    if (raw.includes('\n') && !licence) {
      failures.push(name + ':' + startLine + ' 注释必须写成单行');
    }
    for (let index = startLine; index <= endLine; index += 1) {
      const text = commentLineText(lines[index - 1] ?? '');
      if (text.length === 0) continue;
      if (FORBIDDEN.test(text)) failures.push(name + ':' + index + ' 注释含过程、设计或理由表达');
      if (FORBIDDEN_PUNCTUATION.test(text)) failures.push(name + ':' + index + ' 注释不要出现冒号或分号');
      if (text.length > MAX_COMMENT_LINE) failures.push(name + ':' + index + ' 注释超过 ' + MAX_COMMENT_LINE + ' 字符');
      if (/[。.]$/.test(text)) failures.push(name + ':' + index + ' 注释结尾不要句号');
    }
  }

  let propsInterfaceDepth = 0;
  lines.forEach((line, index) => {
    if (
      /^export (default )?(async )?function \w+/.test(line) ||
      /^export const \w+ = (memo|forwardRef|dynamic)\(/.test(line)
    ) {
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
  for (const failure of failures.slice(0, 80)) console.error('  ' + failure);
  process.exit(1);
}

console.log('VERIFY_COMMENTS_OK exports=' + exportCount + ' propsInterfaces=' + propsInterfaceCount);
