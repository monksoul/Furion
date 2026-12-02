/** JWT 负载，字段全部按不可信输入处理 */
type JwtPayload = Record<string, unknown>;

function decodeBase64Url(segment: string): string | null {
  if (typeof atob !== 'function') return null;
  try {
    const normalized = segment.replaceAll('-', '+').replaceAll('_', '/');
    const padded = normalized + '='.repeat((4 - (normalized.length % 4)) % 4);
    const binary = atob(padded);
    const bytes = Uint8Array.from(binary, (character) => character.charCodeAt(0));
    return new TextDecoder().decode(bytes);
  } catch {
    return null;
  }
}

/**
 * 读取访问令牌的 JWT 负载
 * 非 JWT、段数不对或 JSON 解析失败时返回 null
 */
export function readAccessTokenClaims(token: string | null): JwtPayload | null {
  if (token === null || token.length === 0) return null;
  const segments = token.split('.');
  if (segments.length !== 3) return null;
  const decoded = decodeBase64Url(segments[1] ?? '');
  if (decoded === null) return null;
  try {
    const value: unknown = JSON.parse(decoded);
    return typeof value === 'object' && value !== null && !Array.isArray(value) ? (value as JwtPayload) : null;
  } catch {
    return null;
  }
}

function readStringList(value: unknown): string[] {
  const list = Array.isArray(value) ? value : [value];
  return list.filter((item): item is string => typeof item === 'string' && item.trim().length > 0).map((item) => item.trim());
}

/** 读取 furion:permission 声明；缺失或类型不对时返回空数组 */
export function readPermissions(claims: JwtPayload | null): string[] {
  if (claims === null) return [];
  return [...new Set(readStringList(claims['furion:permission']))];
}

/** 强制改密声明的名称 */
export const MUST_CHANGE_PASSWORD_CLAIM = 'furion:must_change_password';

/**
 * 读取强制改密声明
 *
 * JWT 里为字符串 `"True"`；缺失、为假或类型不对时返回 false
 *
 * @param claims JWT 负载
 * @returns 是否必须先修改口令
 */
export function readMustChangePassword(claims: JwtPayload | null): boolean {
  if (claims === null) return false;
  const value = claims[MUST_CHANGE_PASSWORD_CLAIM];
  if (value === true) return true;
  return typeof value === 'string' && value.trim().toLowerCase() === 'true';
}

/** 读取 tenant_id 声明；缺失时为 null */
export function readTenantId(claims: JwtPayload | null): string | null {
  if (claims === null) return null;
  return readStringList(claims['tenant_id'])[0] ?? null;
}

/** 由完整权限码派生控制台能力 */
export { deriveCapabilities } from '@/lib/authz';
