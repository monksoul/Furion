import { readFileSync, readdirSync } from 'node:fs';
import { join } from 'node:path';
import ts from 'typescript';
import { describe, expect, it } from 'vitest';
import en from '../../messages/en.json';
import zhCN from '../../messages/zh-CN.json';

function flatten(value: unknown, prefix = ''): Record<string, string> {
  const result: Record<string, string> = {};
  if (value === null || typeof value !== 'object' || Array.isArray(value)) return result;
  for (const [key, child] of Object.entries(value as Record<string, unknown>)) {
    const next = prefix === '' ? key : prefix + '.' + key;
    if (child !== null && typeof child === 'object' && !Array.isArray(child)) {
      Object.assign(result, flatten(child, next));
    } else {
      result[next] = String(child);
    }
  }
  return result;
}

function placeholders(value: string): string[] {
  const found = new Set<string>();
  for (const match of value.matchAll(/\{\s*([A-Za-z][\w]*)/g)) {
    if (match[1] !== undefined) found.add(match[1]);
  }
  return [...found].sort();
}

function sourceFiles(directory: string): string[] {
  const files: string[] = [];
  for (const entry of readdirSync(directory, { withFileTypes: true })) {
    const full = join(directory, entry.name);
    if (entry.isDirectory()) files.push(...sourceFiles(full));
    else if (full.endsWith('.tsx')) files.push(full);
  }
  return files;
}

const zh = flatten(zhCN);
const english = flatten(en);
const keys = Object.keys(zh).sort();
const allowedHardcoded = new Set(['baiqian']);
const unlocalizedFiles = new Set(['src/app/global-error.tsx', 'src/app/global-not-found.tsx']);

describe('全量文案质量', () => {
  it('中英文占位符完全一致且没有空白问题', () => {
    for (const key of keys) {
      expect(placeholders(zh[key] ?? ''), '中文占位符与英文不一致：' + key).toEqual(placeholders(english[key] ?? ''));
      for (const value of [zh[key] ?? '', english[key] ?? '']) {
        expect(value.length, '文案为空：' + key).toBeGreaterThan(0);
        expect(value, '文案首尾有空白：' + key).toBe(value.trim());
        expect(value, '文案含连续空白：' + key).not.toMatch(/\s{2,}/);
      }
    }
  });

  it('英文文案不混入中文，语言名称除外', () => {
    for (const key of keys) {
      if (key === 'commandBar.languageZh') continue;
      expect(english[key] ?? '', '英文文案含中文：' + key).not.toMatch(/[\u4e00-\u9fff]/);
    }
  });

  it('不存在重复的长文案', () => {
    for (const [label, values] of [
      ['中文', zh],
      ['英文', english],
    ] as const) {
      const groups = new Map<string, string[]>();
      for (const key of keys) {
        const value = values[key] ?? '';
        if (value.length < 20) continue;
        const group = groups.get(value) ?? [];
        group.push(key);
        groups.set(value, group);
      }
      const duplicated = [...groups.entries()].filter(([, group]) => group.length > 1);
      expect(duplicated, label + '存在重复长文案：' + JSON.stringify(duplicated)).toEqual([]);
    }
  });

  it('普通页面不硬编码可见文案', () => {
    const failures: string[] = [];
    for (const file of sourceFiles(join(process.cwd(), 'src'))) {
      const relative = file.replace(process.cwd() + '\\', '').replaceAll('\\', '/');
      if (unlocalizedFiles.has(relative)) continue;
      const source = readFileSync(file, 'utf8');
      const sourceFile = ts.createSourceFile(file, source, ts.ScriptTarget.Latest, true, ts.ScriptKind.TSX);
      const visit = (node: ts.Node) => {
        if (ts.isJsxText(node) && /[\p{L}\p{N}]/u.test(node.text)) {
          const line = sourceFile.getLineAndCharacterOfPosition(node.getStart(sourceFile)).line + 1;
          failures.push(relative + ':' + line + ' ' + node.text.trim());
        }
        if (
          ts.isJsxAttribute(node) &&
          ts.isIdentifier(node.name) &&
          ['label', 'title', 'description', 'placeholder', 'aria-label'].includes(node.name.text)
        ) {
          if (
            node.initializer !== undefined &&
            ts.isStringLiteral(node.initializer) &&
            node.initializer.text.length > 0
          ) {
            const value = node.initializer.text;
            if (!allowedHardcoded.has(value)) {
              const line = sourceFile.getLineAndCharacterOfPosition(node.getStart(sourceFile)).line + 1;
              failures.push(relative + ':' + line + ' ' + value);
            }
          }
        }
        ts.forEachChild(node, visit);
      };
      visit(sourceFile);
    }
    expect(failures, '存在硬编码文案：' + failures.join(', ')).toEqual([]);
  });
});
