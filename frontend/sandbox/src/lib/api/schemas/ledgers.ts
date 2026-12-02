import { z } from 'zod';
import { NullableText } from './shared';

/** 待重启 `reason` 的全部取值 */
export const PENDING_RESTART_REASONS = ['unload', 'disable', 'upgrade', 'contract'] as const;

/**
 * 待重启 `reason`
 *
 * 保留字符串类型，未知值不导致解析失败
 */
export const PendingRestartReasonSchema = z.string();
export type PendingRestartReason = z.infer<typeof PendingRestartReasonSchema>;

/** 待重启条目 */
export const PendingRestartSchema = z.object({
  pluginId: z.string(),
  version: z.string(),
  reason: PendingRestartReasonSchema
}).loose();
export type PendingRestart = z.infer<typeof PendingRestartSchema>;

/** 待清理条目 */
export const PendingCleanupSchema = z.object({ pluginId: z.string() }).loose();
export type PendingCleanup = z.infer<typeof PendingCleanupSchema>;

/**
 * 放弃清理的死信条目
 *
 * `attempts` 为连续失败次数；旧宿主没有该端点
 */
export const CleanupDeadLetterSchema = z.object({
  pluginId: z.string(),
  attempts: z.number().int()
}).loose();
export type CleanupDeadLetter = z.infer<typeof CleanupDeadLetterSchema>;

/** 残留持有源；旧后端不带这些字段 */
export const ResidueLeakSchema = z.object({
  source: z.string(),
  retainedCount: z.number().int().nullable().default(null),
  recommendation: z.string(),
  detail: NullableText
}).loose();
export type ResidueLeak = z.infer<typeof ResidueLeakSchema>;

/**
 * 残留探针检查结果
 *
 * `status` 取 clean/leak/failed/unknown；failed 与 unknown 不算成功
 */
export const ResidueProbeSchema = z.object({
  source: z.string(),
  status: z.enum(['clean', 'leak', 'failed', 'unknown'])
}).loose();
export type ResidueProbe = z.infer<typeof ResidueProbeSchema>;

/**
 * 一个插件最近一次卸载残留报告
 *
 * `status` 取 clean/no-load-context/restart-pending/leak-suspected；
 * `clean` 不等于零残留；字段保留字符串类型以接受新状态
 */
export const ResidueSchema = z.object({
  pluginId: z.string(),
  status: z.enum(['clean', 'no-load-context', 'restart-pending', 'leak-suspected']).or(z.string()),
  /** 是否留有升级备份目录；旧后端不带这个字段 */
  staleBackup: z.boolean().default(false),
  /** 已定位的残留持有源 */
  leaks: z.array(ResidueLeakSchema).default([]),
  /** 本次诊断逐个探针的检查结果 */
  probes: z.array(ResidueProbeSchema).default([]),
  /** 未定位到持有源时的候选线索 */
  suspectedCauses: z.array(z.string()).default([]),
  /** 需要深度取证时的下一步提示 */
  deepDiagnosisHint: NullableText.optional()
}).loose();
export type Residue = z.infer<typeof ResidueSchema>;
