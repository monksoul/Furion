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
  type TrustedAuthor
} from '@/lib/api/schemas';
import { read } from './read';

/**
 * 完整插件列表。后端有意返回全部已安装行。
 * 缺少 `plugins.view` 时传 `enabled=false`，不要用一次注定 403 的请求去探测权限。
 */
export function usePlugins(enabled = true): SWRResponse<PluginList, ApiError> {
  const key = enabled ? apiKeys.pluginsFor(getRequestCulture()) : null;
  return useSWR(key, (path: string) => read(PluginListSchema, path));
}

/** 选中行的插件详情；名称与描述跟随当前界面语言。 */
export function usePluginDetail(id: string | null): SWRResponse<PluginDetail, ApiError> {
  const key = id === null ? null : apiKeys.pluginFor(id, getRequestCulture());
  return useSWR(key, (path: string) => read(PluginDetailSchema, path), {
    keepPreviousData: true
  });
}

/** 等待下次宿主重启生效的操作。 */
export function usePendingRestarts(enabled = true): SWRResponse<PendingRestart[], ApiError> {
  return useSWR(enabled ? apiKeys.pendingRestarts : null, () => read(z.array(PendingRestartSchema), '/plugins/pending-restarts'));
}

/** 等待下次宿主重启后物理清理的文件。 */
export function usePendingCleanup(enabled = true): SWRResponse<PendingCleanup[], ApiError> {
  return useSWR(enabled ? apiKeys.pendingCleanup : null, () => read(z.array(PendingCleanupSchema), '/plugins/pending-cleanup'));
}

/** 每个插件最近一次卸载残留报告。 */
export function useResidue(enabled = true): SWRResponse<Residue[], ApiError> {
  return useSWR(enabled ? apiKeys.residue : null, () => read(z.array(ResidueSchema), '/plugins/residue'));
}

/**
 * 多次删除失败后被放弃清理的死信。
 *
 * 权限沿用 plugins.view（调用方在缺少该能力时传 `enabled=false`）；
 * 旧宿主没有该端点，调用方用 {@link isCleanupDeadLettersUnavailable}
 * 判断 404 后整块隐藏。
 */
export function useCleanupDeadLetters(enabled = true): SWRResponse<CleanupDeadLetter[], ApiError> {
  return useSWR(enabled ? apiKeys.cleanupDeadLetters : null, (key: string) => read(z.array(CleanupDeadLetterSchema), key));
}

/** 死信端点不存在：只有旧宿主的 404 才算能力缺失；403 是权限异常，必须展示。 */
export function isCleanupDeadLettersUnavailable(error: unknown): boolean {
  return error instanceof ApiError && error.status === 404;
}

/** 受信作者清单。 */
export function useTrustedAuthors(): SWRResponse<TrustedAuthor[], ApiError> {
  return useSWR(apiKeys.trustedAuthors, () => read(TrustedAuthorListSchema, '/plugins/trusted-authors'));
}

/**
 * 管理动作审计记录。
 *
 * 宿主返回从新到旧的裸数组，`limit` 由宿主夹取 1..500；审计存储不可用时端点
 * 返回 503 空 body，由调用方按状态码给专用错误态。审计是历史台账，不随窗口聚焦自动重取。
 *
 * @param limit 读取条数
 * @param enabled 是否发请求；缺少 plugins.view 时传 false
 * @returns 审计记录与四态
 */
export function useAudits(limit: number, enabled = true): SWRResponse<AuditEntry[], ApiError> {
  return useSWR(
    enabled ? apiKeys.audits(limit) : null,
    (key: string) => read(AuditEntryListSchema, key),
    { revalidateOnFocus: false, shouldRetryOnError: false }
  );
}
