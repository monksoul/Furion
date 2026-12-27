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
  PluginManifestSchema,
  PluginProcessSchema,
  ResidueSchema,
  TrustedAuthorListSchema,
  type AuditEntry,
  type CleanupDeadLetter,
  type PendingCleanup,
  type PendingRestart,
  type PluginDetail,
  type PluginList,
  type PluginManifest,
  type PluginProcess,
  type Residue,
  type TrustedAuthor,
} from '@/lib/api/schemas';
import { read } from './read';

/** 完整插件列表 */
export function usePlugins(enabled = true): SWRResponse<PluginList, ApiError> {
  const key = enabled ? apiKeys.pluginsFor(getRequestCulture()) : null;
  return useSWR(key, (path: string) => read(PluginListSchema, path));
}

/** 选中行的插件详情 */
export function usePluginDetail(id: string | null): SWRResponse<PluginDetail, ApiError> {
  const key = id === null ? null : apiKeys.pluginFor(id, getRequestCulture());
  return useSWR(key, (path: string) => read(PluginDetailSchema, path), {
    keepPreviousData: true,
  });
}

/** 插件清单文件 */
export function usePluginManifest(id: string | null): SWRResponse<PluginManifest, ApiError> {
  const key = id === null ? null : apiKeys.pluginManifest(id);
  return useSWR(key, (path: string) => read(PluginManifestSchema, path));
}

/** 进程型插件运行信息 */
export function usePluginProcess(id: string | null, refreshMs: number): SWRResponse<PluginProcess, ApiError> {
  const key = id === null ? null : apiKeys.pluginProcess(id);
  return useSWR(key, (path: string) => read(PluginProcessSchema, path), {
    refreshInterval: refreshMs,
    keepPreviousData: true,
    revalidateOnFocus: false,
    shouldRetryOnError: false,
  });
}

/** 等待下次宿主重启生效的操作 */
export function usePendingRestarts(enabled = true): SWRResponse<PendingRestart[], ApiError> {
  return useSWR(enabled ? apiKeys.pendingRestarts : null, () =>
    read(z.array(PendingRestartSchema), '/plugins/pending-restarts'),
  );
}

/** 等待下次宿主重启后物理清理的文件 */
export function usePendingCleanup(enabled = true): SWRResponse<PendingCleanup[], ApiError> {
  return useSWR(enabled ? apiKeys.pendingCleanup : null, () =>
    read(z.array(PendingCleanupSchema), '/plugins/pending-cleanup'),
  );
}

/** 每个插件最近一次卸载残留报告 */
export function useResidue(enabled = true): SWRResponse<Residue[], ApiError> {
  return useSWR(enabled ? apiKeys.residue : null, () => read(z.array(ResidueSchema), '/plugins/residue'));
}

/** 多次删除失败后被放弃清理的死信 */
export function useCleanupDeadLetters(enabled = true): SWRResponse<CleanupDeadLetter[], ApiError> {
  return useSWR(enabled ? apiKeys.cleanupDeadLetters : null, (key: string) =>
    read(z.array(CleanupDeadLetterSchema), key),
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
