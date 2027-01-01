'use client';

import { useCallback, useState } from 'react';
import { useTranslations } from 'next-intl';
import { useToast } from '@astryxdesign/core/Toast';
import { apiKeys } from '@/lib/api/keys';
import { useAccessMutation } from '@/lib/api/hooks';
import { useRefreshAfterWrite } from '@/hooks/use-refresh-after-write';
import type { AccessRole } from '@/lib/api/schemas';
import type { AccessRoleFormValues } from '@/components/access/AccessRoleDialog';

/** 角色写操作 */
export interface AccessRolesActions {
  /** 保存中 */
  isSaving: boolean;
  /** 最近一次保存错误 */
  saveError: unknown;
  /** 清空最近一次保存错误 */
  clearSaveError: () => void;
  /** 新建或更新角色 */
  saveRole: (values: AccessRoleFormValues, role: AccessRole | null) => Promise<boolean>;
  /** 全量替换角色权限 */
  savePermissions: (roleId: string, permissions: string[]) => Promise<boolean>;
  /** 删除角色 */
  removeRole: (roleId: string) => Promise<boolean>;
}

/** 角色写操作与结果提示 */
export function useAccessRolesActions(refresh: () => Promise<unknown>): AccessRolesActions {
  const t = useTranslations('access');
  const toast = useToast();
  const refreshAfterWrite = useRefreshAfterWrite();
  const mutation = useAccessMutation();
  const [saveError, setSaveError] = useState<unknown>(null);
  const clearSaveError = useCallback(() => setSaveError(null), []);

  const run = async (input: { path: string; method: 'POST' | 'PUT' | 'DELETE'; body?: unknown }): Promise<boolean> => {
    setSaveError(null);
    try {
      await mutation.trigger(input);
      return true;
    } catch (error) {
      setSaveError(error);
      return false;
    }
  };

  return {
    isSaving: mutation.isMutating,
    saveError,
    clearSaveError,
    saveRole: async (values, role) => {
      const body = { name: values.name, description: values.description.length > 0 ? values.description : null };
      const ok = await run(
        role === null
          ? { path: apiKeys.accessRoles, method: 'POST', body }
          : { path: apiKeys.accessRoles + '/' + encodeURIComponent(role.id), method: 'PUT', body },
      );
      if (!ok) return false;
      await refreshAfterWrite(refresh);
      toast({ body: t('saved'), type: 'info', uniqueID: 'access-role-saved' });
      return true;
    },
    savePermissions: async (roleId, permissions) => {
      const ok = await run({
        path: apiKeys.accessRolePermissions(roleId),
        method: 'PUT',
        body: { permissions },
      });
      if (!ok) return false;
      await refreshAfterWrite(refresh);
      toast({ body: t('saved'), type: 'info', uniqueID: 'access-role-permissions-saved' });
      return true;
    },
    removeRole: async (roleId) => {
      const ok = await run({ path: apiKeys.accessRoles + '/' + encodeURIComponent(roleId), method: 'DELETE' });
      if (!ok) return false;
      await refreshAfterWrite(refresh);
      toast({ body: t('deleted'), type: 'info', uniqueID: 'access-role-deleted' });
      return true;
    },
  };
}
