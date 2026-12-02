import { readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { describe, expect, it } from 'vitest';
import zhCN from '../../messages/zh-CN.json';
import en from '../../messages/en.json';

/** 把嵌套消息对象摊平成文案键集合。 */
function flattenKeys(value: unknown, prefix = ''): Set<string> {
  const keys = new Set<string>();
  if (value === null || typeof value !== 'object' || Array.isArray(value)) return keys;
  for (const [key, child] of Object.entries(value as Record<string, unknown>)) {
    const next = prefix === '' ? key : prefix + '.' + key;
    if (child !== null && typeof child === 'object' && !Array.isArray(child)) {
      for (const nested of flattenKeys(child, next)) keys.add(nested);
    } else {
      keys.add(next);
    }
  }
  return keys;
}

const zhKeys = flattenKeys(zhCN);
const enKeys = flattenKeys(en);

describe('文案与错误码对账', () => {
  it('中文与英文的文案键集合一致', () => {
    expect([...zhKeys].filter((key) => !enKeys.has(key))).toEqual([]);
    expect([...enKeys].filter((key) => !zhKeys.has(key))).toEqual([]);
  });

  it('错误码映射引用的文案键在中英文案中都存在', () => {
    const source = readFileSync(resolve(process.cwd(), 'src/lib/error-code-messages.ts'), 'utf8');
    const referenced = new Set([...source.matchAll(/'(errors\.[A-Za-z0-9]+\.(?:message|next))'/g)].map((match) => match[1] ?? ''));
    expect(referenced.size).toBeGreaterThan(40);
    expect([...referenced].filter((key) => !zhKeys.has(key))).toEqual([]);
    expect([...referenced].filter((key) => !enKeys.has(key))).toEqual([]);
  });
});
