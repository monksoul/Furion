import { z } from 'zod';
import { apiRequest } from '@/lib/api/client';
import {
  CleanupDeadLetterSchema,
  PendingCleanupSchema,
  PendingRestartSchema,
  PluginDetailSchema,
  OperationResultSchema,
  PluginListSchema,
  ResidueSchema,
  type OperationResult,
} from '@/lib/api/schemas';
import { ApiError } from '@/lib/errors';
import type { OperationEvidence, OperationReceipt } from '@/lib/tasks/receipt';

/** 解析操作结果 */
export function parseOperation(raw: unknown): OperationResult {
  const parsed = OperationResultSchema.safeParse(raw);
  if (!parsed.success) {
    throw new ApiError({
      status: 0,
      code: 'console.schema_mismatch',
      message: 'The operation response does not match the console contract.',
      kind: 'schema',
    });
  }
  return parsed.data;
}

/** 一次可选回读的结果 */
interface OptionalRead<T> {
  /** 读取成功 */
  ok: boolean;
  /** 校验后的数据 */
  value: T | null;
}

/** 读取一个可选接口 */
async function readOptional<T>(
  schema: z.ZodType<T>,
  path: string,
  options: { allowNotFound?: boolean } = {},
): Promise<OptionalRead<T>> {
  try {
    const parsed = schema.safeParse(await apiRequest<unknown>(path));
    return parsed.success ? { ok: true, value: parsed.data } : { ok: false, value: null };
  } catch (error) {
    if (options.allowNotFound === true && error instanceof ApiError && error.status === 404) {
      return { ok: true, value: null };
    }
    return { ok: false, value: null };
  }
}

/** 写操作后回读资源状态与待处理台账 */
export async function readEvidence(
  pluginId: string | null,
  versionBefore: string | null,
  includeDetail = true,
): Promise<OperationEvidence | null> {
  if (pluginId === null || pluginId.length === 0) return null;
  const encoded = encodeURIComponent(pluginId);
  const [list, detail, restarts, cleanup, deadLetters, residue] = await Promise.all([
    readOptional(PluginListSchema, '/plugins'),
    includeDetail
      ? readOptional(PluginDetailSchema, '/plugins/' + encoded)
      : Promise.resolve<OptionalRead<never>>({ ok: false, value: null }),
    readOptional(z.array(PendingRestartSchema), '/plugins/pending-restarts'),
    readOptional(z.array(PendingCleanupSchema), '/plugins/pending-cleanup'),
    readOptional(z.array(CleanupDeadLetterSchema), '/plugins/cleanup-dead-letters', { allowNotFound: true }),
    readOptional(z.array(ResidueSchema), '/plugins/residue'),
  ]);
  return {
    pluginId,
    row: list.value?.items.find((item) => item.pluginId === pluginId) ?? null,
    detail: detail.value,
    pendingRestarts: restarts.value ?? [],
    pendingCleanup: (cleanup.value ?? []).map((entry) => entry.pluginId),
    deadLetters: deadLetters.value ?? [],
    residues: residue.value ?? [],
    versionBefore,
    reads: {
      list: list.ok,
      detail: detail.ok,
      pendingRestarts: restarts.ok,
      pendingCleanup: cleanup.ok,
      deadLetters: deadLetters.ok,
      residue: residue.ok,
    },
  };
}

/** 证据缺失时的保守回执 */
export function unconfirmedReceipt(): OperationReceipt {
  return {
    outcome: 'accepted',
    messageKey: 'task.receipt.unconfirmed',
    caveatKey: null,
    nextStepKey: 'task.receipt.refreshList',
    reason: null,
    targetVersion: null,
    detail: null,
  };
}
