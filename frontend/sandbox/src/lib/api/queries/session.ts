import { getAccessToken } from '@/lib/auth/session';
import { deriveCapabilities, readAccessTokenClaims, readMustChangePassword, readPermissions, readTenantId } from '@/lib/auth/token';
import { grantsPermission, SANDBOX_PERMISSIONS } from '@/lib/authz';
import { ApiError } from '@/lib/errors';
import { apiRequest } from '@/lib/api/client';
import { apiKeys } from '@/lib/api/keys';
import { SANDBOX_VERSION } from '@/lib/version';
import { CurrentUserSchema, type Account } from '@/lib/api/schemas';
import { read } from './read';

/**
 * 探测管理面是否接受当前会话
 *
 * 只有引导接口的 403 算阻断；网络与契约错误不算
 */
async function probeManagingBlocked(permissions: readonly string[]): Promise<boolean> {
  if (!grantsPermission(permissions, SANDBOX_PERMISSIONS.pluginsView)) return false;
  try {
    await apiRequest<unknown>(apiKeys.bootstrap);
    return false;
  } catch (error) {
    return error instanceof ApiError && error.status === 403;
  }
}

/**
 * 读取当前会话的账户
 *
 * 用户与角色来自 `/auth/me`；权限与租户来自内存访问令牌的 JWT 负载
 * 令牌无效时权限为空、能力全为 false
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
    capabilities: deriveCapabilities(permissions),
    mustChangePassword: readMustChangePassword(claims),
    managingBlocked: await probeManagingBlocked(permissions)
  };
}
