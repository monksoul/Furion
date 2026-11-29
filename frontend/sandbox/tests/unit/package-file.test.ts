import { describe, expect, it } from 'vitest';
import { PackageFileSchema } from '@/lib/plugins/package-file';

/** 取校验失败时的提示键；成功返回 null。 */
function errorKeyFor(value: unknown): string | null {
  const parsed = PackageFileSchema.safeParse(value);
  if (parsed.success) return null;
  return parsed.error.issues[0]?.message ?? null;
}

describe('插件包选择校验', () => {
  it('接受 .fpkg 文件，扩展名大小写不敏感', () => {
    expect(errorKeyFor(new File(['x'], 'demo.fpkg'))).toBeNull();
    expect(errorKeyFor(new File(['x'], 'DEMO.FPKG'))).toBeNull();
  });

  it('没选文件时提示必须选择文件', () => {
    expect(errorKeyFor(null)).toBe('validation.packageRequired');
    expect(errorKeyFor(undefined)).toBe('validation.packageRequired');
  });

  it('扩展名不对时在选文件阶段就拦下，不把注定被拒绝的包传上去', () => {
    expect(errorKeyFor(new File(['x'], 'demo.zip'))).toBe('validation.packageExtension');
    expect(errorKeyFor(new File(['x'], 'demo'))).toBe('validation.packageExtension');
    expect(errorKeyFor(new File(['x'], 'demo.fpkg.txt'))).toBe('validation.packageExtension');
  });
});
