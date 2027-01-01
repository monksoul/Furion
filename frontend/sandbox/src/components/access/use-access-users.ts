'use client';

import { useCallback, useState } from 'react';
import { useTranslations } from 'next-intl';
import { useToast } from '@astryxdesign/core/Toast';
import { apiKeys } from '@/lib/api/keys';
import { useAccessMutation } from '@/lib/api/hooks';
import { useRefreshAfterWrite } from '@/hooks/use-refresh-after-write';
import type { AccessUser } from '@/lib/api/schemas';
import type { AccessUserFormValues } from '@/components/access/AccessUserDialog';

/** 用户写操作 */
export interface AccessUsersActions {
  /** 保存中 */
  isSaving: boolean;
  /** 最近一次保存错误 */
  saveError: unknown;
  /** 清空最近一次保存错误 */
  clearSaveError: () => void;
  /** 新建或更新用户 */
  saveUser: (values: AccessUserFormValues, user: AccessUser | null) => Promise<boolean>;
  /** 重置口令 */
  savePassword: (userId: string, newPassword: string) => Promise<boolean>;
  /** 全量替换角色分配 */
  saveRoles: (userId: string, roleIds: string[]) => Promise<boolean>;
  /** 删除用户 */
  removeUser: (userId: string) => Promise<boolean>;
}

/** 用户写操作与结果提示 */
export function useAccessUsersActions(refresh: () => Promise<unknown>): AccessUsersActions {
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
    saveUser: async (values, user) => {
      const ok = await run(
        user === null
          ? {
              path: apiKeys.accessUsers,
              method: 'POST',
              body: {
                username: values.username,
                displayName: values.displayName,
                email: values.email.length > 0 ? values.email : null,
                password: values.password,
              },
            }
          : {
              path: apiKeys.accessUsers + '/' + encodeURIComponent(user.id),
              method: 'PUT',
              body: {
                displayName: values.displayName,
                email: values.email.length > 0 ? values.email : null,
                isEnabled: values.isEnabled,
              },
            },
      );
      if (!ok) return false;
      await refreshAfterWrite(refresh);
      toast({ body: t('saved'), type: 'info', uniqueID: 'access-user-saved' });
      return true;
    },
    savePassword: async (userId, newPassword) => {
      const ok = await run({
        path: apiKeys.accessUsers + '/' + encodeURIComponent(userId) + '/password',
        method: 'POST',
        body: { newPassword },
      });
      if (!ok) return false;
      toast({ body: t('passwordReset'), type: 'info', uniqueID: 'access-password-reset' });
      return true;
    },
    saveRoles: async (userId, roleIds) => {
      const ok = await run({ path: apiKeys.accessUserRoles(userId), method: 'PUT', body: { roleIds } });
      if (!ok) return false;
      await refreshAfterWrite(refresh);
      toast({ body: t('saved'), type: 'info', uniqueID: 'access-user-roles-saved' });
      return true;
    },
    removeUser: async (userId) => {
      const ok = await run({ path: apiKeys.accessUsers + '/' + encodeURIComponent(userId), method: 'DELETE' });
      if (!ok) return false;
      await refreshAfterWrite(refresh);
      toast({ body: t('deleted'), type: 'info', uniqueID: 'access-user-deleted' });
      return true;
    },
  };
}
