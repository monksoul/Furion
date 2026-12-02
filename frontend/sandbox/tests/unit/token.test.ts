import { describe, expect, it } from 'vitest';
import {
  deriveCapabilities,
  readAccessTokenClaims,
  readMustChangePassword,
  readPermissions,
  readTenantId
} from '@/lib/auth/token';

function token(payload: Record<string, unknown>): string {
  const encoded = Buffer.from(JSON.stringify(payload)).toString('base64url');
  return encoded + '.' + encoded + '.signature';
}

describe('访问令牌声明', () => {
  it('解码 JWT 负载', () => {
    const claims = readAccessTokenClaims(token({ tenant_id: 't1', 'furion:permission': ['a'] }));
    expect(claims?.['tenant_id']).toBe('t1');
  });

  it('非 JWT 或解析失败时返回空', () => {
    expect(readAccessTokenClaims('mock-access')).toBeNull();
    expect(readAccessTokenClaims('a.b')).toBeNull();
    expect(readAccessTokenClaims(null)).toBeNull();
  });

  it('读取字符串或数组形式的权限与租户', () => {
    expect(readPermissions({ 'furion:permission': 'a' })).toEqual(['a']);
    expect(readPermissions({ 'furion:permission': ['a', 'b', 'a', 3] })).toEqual(['a', 'b']);
    expect(readPermissions(null)).toEqual([]);
    expect(readTenantId({ tenant_id: 't1' })).toBe('t1');
    expect(readTenantId({})).toBeNull();
  });

  it('读取强制改密声明，只认真值', () => {
    expect(readMustChangePassword({ 'furion:must_change_password': 'True' })).toBe(true);
    expect(readMustChangePassword({ 'furion:must_change_password': true })).toBe(true);
    expect(readMustChangePassword({ 'furion:must_change_password': 'false' })).toBe(false);
    expect(readMustChangePassword({})).toBe(false);
    expect(readMustChangePassword(null)).toBe(false);
  });

  it('按完整权限码派生控制台能力，星号代表全部', () => {
    const none = deriveCapabilities([]);
    expect(Object.values(none).every((value) => value === false)).toBe(true);
    const capabilities = deriveCapabilities([
      'furion-sandbox.plugins.view',
      'furion-sandbox.host.restart'
    ]);
    expect(capabilities.pluginsView).toBe(true);
    expect(capabilities.hostRestart).toBe(true);
    expect(capabilities.pluginsManage).toBe(false);
    expect(capabilities.pluginsInstall).toBe(false);
    expect(Object.values(deriveCapabilities(['*'])).every(Boolean)).toBe(true);
  });
});
