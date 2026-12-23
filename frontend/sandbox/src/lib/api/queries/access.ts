'use client';

import useSWR, { type SWRResponse } from 'swr';
import { apiKeys } from '@/lib/api/keys';
import { ApiError } from '@/lib/errors';
import {
  AccessIdListSchema,
  AccessPermissionSchema,
  AccessRoleSchema,
  AccessStatusSchema,
  AccessUserSchema,
  type AccessPermission,
  type AccessRole,
  type AccessStatus,
  type AccessUser,
} from '@/lib/api/schemas';
import { read } from './read';

/** 读取访问管理面状态 */
export function useAccessStatus(enabled = true): SWRResponse<AccessStatus, ApiError> {
  return useSWR(enabled ? apiKeys.accessStatus : null, (path: string) => read(AccessStatusSchema, path), {
    revalidateOnFocus: false,
    shouldRetryOnError: false,
  });
}

/** 读取用户列表 */
export function useAccessUsers(enabled = true): SWRResponse<AccessUser[], ApiError> {
  return useSWR(enabled ? apiKeys.accessUsers : null, (path: string) => read(AccessUserSchema.array(), path), {
    revalidateOnFocus: false,
    shouldRetryOnError: false,
  });
}

/** 读取角色列表 */
export function useAccessRoles(enabled = true): SWRResponse<AccessRole[], ApiError> {
  return useSWR(enabled ? apiKeys.accessRoles : null, (path: string) => read(AccessRoleSchema.array(), path), {
    revalidateOnFocus: false,
    shouldRetryOnError: false,
  });
}

/** 读取权限目录 */
export function useAccessPermissions(enabled = true): SWRResponse<AccessPermission[], ApiError> {
  return useSWR(
    enabled ? apiKeys.accessPermissions : null,
    (path: string) => read(AccessPermissionSchema.array(), path),
    { revalidateOnFocus: false, shouldRetryOnError: false },
  );
}

/** 读取用户已分配的角色标识 */
export function useAccessUserRoles(userId: string | null): SWRResponse<string[], ApiError> {
  return useSWR(
    userId === null ? null : apiKeys.accessUserRoles(userId),
    (path: string) => read(AccessIdListSchema, path),
    { revalidateOnFocus: false, shouldRetryOnError: false },
  );
}

/** 读取角色已授予的权限码 */
export function useAccessRolePermissions(roleId: string | null): SWRResponse<string[], ApiError> {
  return useSWR(
    roleId === null ? null : apiKeys.accessRolePermissions(roleId),
    (path: string) => read(AccessIdListSchema, path),
    { revalidateOnFocus: false, shouldRetryOnError: false },
  );
}
