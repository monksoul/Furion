import { getAccessToken } from '@/lib/auth/session';
import { deriveCapabilities, readAccessTokenClaims, readPermissions, readTenantId } from '@/lib/auth/token';
import { SANDBOX_VERSION } from '@/lib/version';
import { CurrentUserSchema, type Account } from '@/lib/api/schemas';
import { read } from './read';

/**
 * 读取当前会话的账户。
 * 用户与角色来自受保护的 /auth/me；权限与租户来自内存访问令牌的 JWT 负载。
 * 令牌不是 JWT、缺少声明或解码失败时权限为空、能力全为 false。
 */
export async function fetchSessionAccount(): Promise<Account> {
  const user = await read(CurrentUserSchema, '/auth/me');
  const claims = readAccessTokenClaims(getAccessToken());
  const permissions = readPermissions(claims);
  return {
    user,
    tenantId: readTenantId(claims),
    sandboxVersion: SANDBOX_VERSION,
    permissions,
    capabilities: deriveCapabilities(permissions)
  };
}
