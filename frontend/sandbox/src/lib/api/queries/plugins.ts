'use client';

import { z } from 'zod';
import useSWR, { type SWRResponse } from 'swr';
import { apiKeys } from '@/lib/api/keys';
import { getRequestCulture } from '@/lib/api/culture';
import { ApiError } from '@/lib/errors';
import {
  AuditEntryListSchema,
  CleanupDeadLetterSchema,
  PendingCleanupSchema,
  PendingRestartSchema,
  PluginDetailSchema,
  PluginListSchema,
  ResidueSchema,
  TrustedAuthorListSchema,
  type AuditEntry,
  type CleanupDeadLetter,
  type PendingCleanup,
  type PendingRestart,
  type PluginDetail,
  type PluginList,
  type Residue,
  type TrustedAuthor,
} from '@/lib/api/schemas';
import { read } from './read';

/** 页面挂载时强制取最新数据，避免异步落账后仍显示旧缓存 */
const REFRESH_ON_MOUNT = { revalidateOnMount: true, dedupingInterval: 0 } as const;
/** 待处理台账非空时轮询，等待宿主后台清理/重启收尾 */
const PENDING_POLL_MS = 5000;

/** 完整插件列表 */
export function usePlugins(enabled = true): SWRResponse<PluginList, ApiError> {
  const key = enabled ? apiKeys.pluginsFor(getRequestCulture()) : null;
  return useSWR(key, (path: string) => read(PluginListSchema, path), REFRESH_ON_MOUNT);
}

/** 选中行的插件详情 */
export function usePluginDetail(id: string | null): SWRResponse<PluginDetail, ApiError> {
  const key = id === null ? null : apiKeys.pluginFor(id, getRequestCulture());
  return useSWR(key, (path: string) => read(PluginDetailSchema, path), {
    ...REFRESH_ON_MOUNT,
    keepPreviousData: true,
  });
}

/** 等待下次宿主重启生效的操作 */
export function usePendingRestarts(enabled = true): SWRResponse<PendingRestart[], ApiError> {
  return useSWR(
    enabled ? apiKeys.pendingRestarts : null,
    () => read(z.array(PendingRestartSchema), '/plugins/pending-restarts'),
    {
      ...REFRESH_ON_MOUNT,
      refreshInterval: (data: PendingRestart[] | undefined) =>
        data !== undefined && data.length > 0 ? PENDING_POLL_MS : 0,
    },
  );
}

/** 等待下次宿主重启后物理清理的文件 */
export function usePendingCleanup(enabled = true): SWRResponse<PendingCleanup[], ApiError> {
  return useSWR(
    enabled ? apiKeys.pendingCleanup : null,
    () => read(z.array(PendingCleanupSchema), '/plugins/pending-cleanup'),
    {
      ...REFRESH_ON_MOUNT,
      refreshInterval: (data: PendingCleanup[] | undefined) =>
        data !== undefined && data.length > 0 ? PENDING_POLL_MS : 0,
    },
  );
}

/** 每个插件最近一次卸载残留报告 */
export function useResidue(enabled = true): SWRResponse<Residue[], ApiError> {
  return useSWR(enabled ? apiKeys.residue : null, () => read(z.array(ResidueSchema), '/plugins/residue'), {
    ...REFRESH_ON_MOUNT,
    refreshInterval: (data: Residue[] | undefined) => (data !== undefined && data.length > 0 ? PENDING_POLL_MS : 0),
  });
}

/** 多次删除失败后被放弃清理的死信 */
export function useCleanupDeadLetters(enabled = true): SWRResponse<CleanupDeadLetter[], ApiError> {
  return useSWR(
    enabled ? apiKeys.cleanupDeadLetters : null,
    (key: string) => read(z.array(CleanupDeadLetterSchema), key),
    {
      ...REFRESH_ON_MOUNT,
      refreshInterval: (data: CleanupDeadLetter[] | undefined) =>
        data !== undefined && data.length > 0 ? PENDING_POLL_MS : 0,
    },
  );
}

/** 死信端点不存在 */
export function isCleanupDeadLettersUnavailable(error: unknown): boolean {
  return error instanceof ApiError && error.status === 404;
}

/** 受信作者清单 */
export function useTrustedAuthors(): SWRResponse<TrustedAuthor[], ApiError> {
  return useSWR(apiKeys.trustedAuthors, () => read(TrustedAuthorListSchema, '/plugins/trusted-authors'));
}

/** 管理动作审计记录 */
export function useAudits(limit: number, enabled = true): SWRResponse<AuditEntry[], ApiError> {
  return useSWR(enabled ? apiKeys.audits(limit) : null, (key: string) => read(AuditEntryListSchema, key), {
    revalidateOnFocus: false,
    shouldRetryOnError: false,
  });
}
