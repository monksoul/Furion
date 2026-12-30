'use client';

import useSWRMutation from 'swr/mutation';
import { apiRequest } from '@/lib/api/client';
import { apiKeys } from '@/lib/api/keys';
import { ApiError } from '@/lib/errors';
import { getProvider } from '@/lib/auth/session';
import {
  AppSettingsWriteSchema,
  FrontendScriptsWriteSchema,
  GarbageCollectionResultSchema,
  OperationResultSchema,
  PluginConfigurationWriteSchema,
  SettingsWriteSchema,
  type AppSettings,
  type AppSettingsWrite,
  type FrontendScriptItem,
  type FrontendScriptsWrite,
  type GarbageCollectionResult,
  type OperationResult,
  type PluginConfigurationWrite,
  type SettingsWrite,
  type TrustedAuthor,
} from '@/lib/api/schemas';

/** 发起一次插件生命周期动作 */
export function useLifecycleMutation(): ReturnType<
  typeof useSWRMutation<OperationResult, ApiError, string, { path: string; method: 'POST' | 'DELETE' }>
> {
  return useSWRMutation(
    apiKeys.plugins,
    async (_key, { arg }: { arg: { path: string; method: 'POST' | 'DELETE' } }) => {
      const parsed = OperationResultSchema.safeParse(await apiRequest<unknown>(arg.path, { method: arg.method }));
      if (!parsed.success) {
        throw new ApiError({
          status: 0,
          code: 'console.schema_mismatch',
          message: 'The operation response does not match the console contract.',
          kind: 'schema',
        });
      }
      return parsed.data;
    },
  );
}

/** 写入一个配置键 */
export function useSettingsMutation(): ReturnType<
  typeof useSWRMutation<SettingsWrite, ApiError, string, { key: string; value: string | null; isSecret?: boolean }>
> {
  return useSWRMutation(
    '/settings',
    async (_key, { arg }: { arg: { key: string; value: string | null; isSecret?: boolean } }) => {
      const body: { value: string | null; isSecret?: true } = { value: arg.value };
      if (arg.isSecret === true) body.isSecret = true;
      const parsed = SettingsWriteSchema.safeParse(
        await apiRequest<unknown>('settings/' + encodeURIComponent(arg.key), {
          method: 'PUT',
          headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify(body),
        }),
      );
      if (!parsed.success) {
        throw new ApiError({
          status: 0,
          code: 'console.schema_mismatch',
          message: 'The settings response does not match the console contract.',
          kind: 'schema',
        });
      }
      return parsed.data;
    },
  );
}

/** 写入插件配置节 */
export function usePluginConfigurationMutation(): ReturnType<
  typeof useSWRMutation<PluginConfigurationWrite, ApiError, string, { pluginId: string; json: string }>
> {
  return useSWRMutation(apiKeys.plugins, async (_key, { arg }: { arg: { pluginId: string; json: string } }) => {
    const parsed = PluginConfigurationWriteSchema.safeParse(
      await apiRequest<unknown>('plugins/' + encodeURIComponent(arg.pluginId) + '/configuration', {
        method: 'PUT',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ json: arg.json }),
      }),
    );
    if (!parsed.success) {
      throw new ApiError({
        status: 0,
        code: 'console.schema_mismatch',
        message: 'The plugin configuration response does not match the console contract.',
        kind: 'schema',
      });
    }
    return parsed.data;
  });
}

/** 写入应用工作区设置 */
export function useAppSettingsMutation(): ReturnType<
  typeof useSWRMutation<AppSettingsWrite, ApiError, string, AppSettings>
> {
  return useSWRMutation(apiKeys.appSettings, async (_key, { arg }: { arg: AppSettings }) => {
    const parsed = AppSettingsWriteSchema.safeParse(
      await apiRequest<unknown>('apps/settings', {
        method: 'PUT',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({
          pinnedPluginIds: arg.pinnedPluginIds,
          groups: arg.groups,
          ungroupedPluginIds: arg.ungroupedPluginIds,
          aliases: arg.aliases,
        }),
      }),
    );
    if (!parsed.success) {
      throw new ApiError({
        status: 0,
        code: 'console.schema_mismatch',
        message: 'The application settings response does not match the console contract.',
        kind: 'schema',
      });
    }
    return parsed.data;
  });
}

/** 保存前端脚本注入配置 */
export function useFrontendScriptsMutation(): ReturnType<
  typeof useSWRMutation<FrontendScriptsWrite, ApiError, string, { items: FrontendScriptItem[] }>
> {
  return useSWRMutation(apiKeys.frontendScripts, async (_key, { arg }: { arg: { items: FrontendScriptItem[] } }) => {
    const parsed = FrontendScriptsWriteSchema.safeParse(
      await apiRequest<unknown>('frontend/scripts', {
        method: 'PUT',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ items: arg.items }),
      }),
    );
    if (!parsed.success) {
      throw new ApiError({
        status: 0,
        code: 'console.schema_mismatch',
        message: 'The frontend scripts response does not match the console contract.',
        kind: 'schema',
      });
    }
    return parsed.data;
  });
}

/** 批准受信作者 */
export function useApproveAuthorMutation(): ReturnType<
  typeof useSWRMutation<TrustedAuthor, ApiError, string, { fingerprint: string; label: string | null }>
> {
  return useSWRMutation(
    apiKeys.trustedAuthors,
    async (_key, { arg }: { arg: { fingerprint: string; label: string | null } }) => {
      return apiRequest<TrustedAuthor>('plugins/trusted-authors', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ fingerprint: arg.fingerprint, label: arg.label }),
      });
    },
  );
}

/** 撤销受信作者 */
export function useRevokeAuthorMutation(): ReturnType<
  typeof useSWRMutation<void, ApiError, string, { fingerprint: string }>
> {
  return useSWRMutation(apiKeys.trustedAuthors, async (_key, { arg }: { arg: { fingerprint: string } }) =>
    apiRequest<void>('plugins/trusted-authors/' + encodeURIComponent(arg.fingerprint), { method: 'DELETE' }),
  );
}

/** 修改当前账号口令 */
export function useChangePassword(): ReturnType<
  typeof useSWRMutation<void, ApiError, string, { currentPassword: string; newPassword: string }>
> {
  return useSWRMutation(
    'profile/password',
    async (_key, { arg }: { arg: { currentPassword: string; newPassword: string } }) => {
      const provider = getProvider();
      if (!provider) {
        throw new ApiError({ status: 0, message: 'No authentication provider is selected; sign in again.' });
      }

      await apiRequest<void>(encodeURIComponent(provider) + '/profile/password', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ currentPassword: arg.currentPassword, newPassword: arg.newPassword }),
      });
    },
  );
}

/** 更新当前账号资料 */
export function useUpdateProfile(): ReturnType<
  typeof useSWRMutation<void, ApiError, string, { displayName: string; email: string | null }>
> {
  return useSWRMutation('profile', async (_key, { arg }: { arg: { displayName: string; email: string | null } }) => {
    const provider = getProvider();
    if (!provider) {
      throw new ApiError({ status: 0, message: 'No authentication provider is selected; sign in again.' });
    }

    await apiRequest<void>(encodeURIComponent(provider) + '/profile', {
      method: 'PUT',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ displayName: arg.displayName, email: arg.email }),
    });
  });
}

/** 强制回收一次宿主托管内存 */
export function useCollectGarbageMutation(): ReturnType<
  typeof useSWRMutation<GarbageCollectionResult, ApiError, string>
> {
  return useSWRMutation(apiKeys.hostMonitor, async () => {
    const parsed = GarbageCollectionResultSchema.safeParse(
      await apiRequest<unknown>('host/memory/collect', { method: 'POST', timeoutMs: 120_000 }),
    );
    if (!parsed.success) {
      throw new ApiError({
        status: 0,
        code: 'console.schema_mismatch',
        message: 'The operation response does not match the console contract.',
        kind: 'schema',
      });
    }
    return parsed.data;
  });
}
