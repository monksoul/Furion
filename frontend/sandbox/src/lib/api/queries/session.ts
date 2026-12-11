import { getAccessToken } from '@/lib/auth/session';
import {
  deriveCapabilities,
  readAccessTokenClaims,
  readMustChangePassword,
  readPermissions,
  readTenantId,
} from '@/lib/auth/token';
import { grantsPermission, SANDBOX_PERMISSIONS } from '@/lib/authz';
import { ApiError } from '@/lib/errors';
import { apiRequest } from '@/lib/api/client';
import { apiKeys } from '@/lib/api/keys';
import { SANDBOX_VERSION } from '@/lib/version';
import { CurrentUserSchema, type Account } from '@/lib/api/schemas';
import { read } from './read';

/** 探测管理面是否接受当前会话 */
async function probeManagingBlocked(permissions: readonly string[]): Promise<boolean> {
  if (!grantsPermission(permissions, SANDBOX_PERMISSIONS.pluginsView)) return false;
  try {
    await apiRequest<unknown>(apiKeys.bootstrap);
    return false;
  } catch (error) {
    return error instanceof ApiError && error.status === 403;
  }
}

/** 读取当前会话的账户 */
export async function fetchSessionAccount(): Promise<Account> {
  const user = await read(CurrentUserSchema, '/auth/me');
  const claims = readAccessTokenClaims(getAccessToken());
  const permissions = readPermissions(claims);
  return {
    user,
    tenantId: readTenantId(claims),
    sandboxVersion: SANDBOX_VERSION,
    permissions,
    mustChangePassword: user.mustChangePassword ?? readMustChangePassword(claims),
    capabilities: deriveCapabilities(permissions),
    managingBlocked: await probeManagingBlocked(permissions),
  };
}
