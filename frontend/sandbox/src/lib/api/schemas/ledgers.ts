import { z } from 'zod';
import { NullableText } from './shared';

/** 待重启 `reason` 的全部取值 */
export const PENDING_RESTART_REASONS = ['unload', 'disable', 'upgrade', 'contract'] as const;

/** 待重启 `reason` */
export const PendingRestartReasonSchema = z.string();
export type PendingRestartReason = z.infer<typeof PendingRestartReasonSchema>;

/** 待重启条目 */
export const PendingRestartSchema = z
  .object({
    pluginId: z.string(),
    version: z.string(),
    reason: PendingRestartReasonSchema,
  })
  .loose();
export type PendingRestart = z.infer<typeof PendingRestartSchema>;

/** 待清理条目 */
export const PendingCleanupSchema = z.object({ pluginId: z.string() }).loose();
export type PendingCleanup = z.infer<typeof PendingCleanupSchema>;

/** 放弃清理的死信条目 */
export const CleanupDeadLetterSchema = z
  .object({
    pluginId: z.string(),
    attempts: z.number().int(),
  })
  .loose();
export type CleanupDeadLetter = z.infer<typeof CleanupDeadLetterSchema>;

/** 残留持有源 */
export const ResidueLeakSchema = z
  .object({
    source: z.string(),
    retainedCount: z.number().int().nullable().default(null),
    recommendation: z.string(),
    detail: NullableText,
  })
  .loose();
export type ResidueLeak = z.infer<typeof ResidueLeakSchema>;

/** 残留探针检查结果 */
export const ResidueProbeSchema = z
  .object({
    source: z.string(),
    status: z.enum(['clean', 'leak', 'failed', 'unknown']),
  })
  .loose();
export type ResidueProbe = z.infer<typeof ResidueProbeSchema>;

/** 一个插件最近一次卸载残留报告 */
export const ResidueSchema = z
  .object({
    pluginId: z.string(),
    status: z.enum(['clean', 'no-load-context', 'restart-pending', 'leak-suspected']).or(z.string()),
    /** 报告生成时间，旧宿主缺省时为空 */
    checkedAtUtc: NullableText.optional(),
    /** 是否留有升级备份目录 */
    staleBackup: z.boolean().default(false),
    /** 已定位的残留持有源 */
    leaks: z.array(ResidueLeakSchema).default([]),
    /** 本次诊断逐个探针的检查结果 */
    probes: z.array(ResidueProbeSchema).default([]),
    /** 未定位到持有源时的候选线索 */
    suspectedCauses: z.array(z.string()).default([]),
    /** 需要深度取证时的下一步提示 */
    deepDiagnosisHint: NullableText.optional(),
  })
  .loose();
export type Residue = z.infer<typeof ResidueSchema>;
