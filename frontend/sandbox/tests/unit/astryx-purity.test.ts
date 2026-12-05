import { readdirSync, readFileSync } from 'node:fs';
import { join, relative } from 'node:path';
import { describe, expect, it } from 'vitest';

const root = process.cwd();
const fallbackPages = new Set(['src/app/global-error.tsx', 'src/app/global-not-found.tsx']);

function sourceFiles(directory: string): string[] {
  const files: string[] = [];
  for (const entry of readdirSync(directory, { withFileTypes: true })) {
    const full = join(directory, entry.name);
    if (entry.isDirectory()) files.push(...sourceFiles(full));
    else if (full.endsWith('.ts') || full.endsWith('.tsx')) files.push(full);
  }
  return files;
}

function allowed(relativePath: string): boolean {
  return fallbackPages.has(relativePath);
}

describe('Astryx 视觉纯净度', () => {
  it('普通页面没有自定义 StyleX、className、内联样式或 xstyle', () => {
    const failures: string[] = [];
    for (const file of sourceFiles(join(root, 'src'))) {
      const relativePath = relative(root, file).replaceAll('\\', '/');
      if (allowed(relativePath)) continue;
      if (relativePath.endsWith('.stylex.ts')) {
        failures.push(relativePath + ' 自定义 StyleX 模块');
        continue;
      }
      const lines = readFileSync(file, 'utf8').split('\n');
      lines.forEach((line, index) => {
        if (/\bstylex\.create\s*\(/.test(line)) failures.push(relativePath + ':' + (index + 1) + ' stylex.create');
        if (/\bclassName\s*=/.test(line)) failures.push(relativePath + ':' + (index + 1) + ' className');
        if (/\bstyle\s*=\s*\{\{/.test(line)) failures.push(relativePath + ':' + (index + 1) + ' inline style');
        if (/\bxstyle\s*=/.test(line)) failures.push(relativePath + ':' + (index + 1) + ' xstyle');
      });
    }
    expect(failures, failures.join('\n')).toEqual([]);
  });
});
