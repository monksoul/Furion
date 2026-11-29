import { z } from 'zod';
import { NullableText } from './shared';

/** 宿主 `FurionDefaults` 登记的待重启原因全集。 */
export const PENDING_RESTART_REASONS = ['unload', 'disable', 'upgrade', 'contract'] as const;

/**
 * 待重启原因。
 *
 * 宿主只登记这四个值；查询结果已由后端按插件状态过滤。
 * 注意：运行期拒绝未知值；类型为字符串，宿主新增原因时无需改类型。
 */
export const PendingRestartReasonSchema = z.string().refine(
  (value) => (PENDING_RESTART_REASONS as readonly string[]).includes(value),
  { error: 'Unknown pending restart reason.' }
);
export type PendingRestartReason = z.infer<typeof PendingRestartReasonSchema>;

/** 待重启条目。 */
export const PendingRestartSchema = z.object({
  pluginId: z.string(),
  version: z.string(),
  reason: PendingRestartReasonSchema
}).loose();
export type PendingRestart = z.infer<typeof PendingRestartSchema>;

/** 待清理条目。 */
export const PendingCleanupSchema = z.object({ pluginId: z.string() }).loose();
export type PendingCleanup = z.infer<typeof PendingCleanupSchema>;

/**
 * 放弃清理的死信条目。
 *
 * 宿主对同一插件连续删除失败后停止重试，留下最后一次的失败次数；
 * 旧宿主没有该端点，调用方必须把 404 当作“能力不存在”而不是数据错误。
 */
export const CleanupDeadLetterSchema = z.object({
  pluginId: z.string(),
  attempts: z.number().int()
}).loose();
export type CleanupDeadLetter = z.infer<typeof CleanupDeadLetterSchema>;

/** 残留持有源；后端旧版本不带这些字段。 */
export const ResidueLeakSchema = z.object({
  source: z.string(),
  retainedCount: z.number().int().nullable().default(null),
  recommendation: z.string(),
  detail: NullableText
}).loose();
export type ResidueLeak = z.infer<typeof ResidueLeakSchema>;

/**
 * 残留探针检查结果。
 *
 * `status` 只取 clean/leak/failed/unknown；failed 与 unknown 都必须显示为“未知”，
 * 不能当作通过。
 */
export const ResidueProbeSchema = z.object({
  source: z.string(),
  status: z.enum(['clean', 'leak', 'failed', 'unknown'])
}).loose();
export type ResidueProbe = z.infer<typeof ResidueProbeSchema>;

/**
 * 一个插件最近一次卸载残留报告。
 *
 * `status` 只取 clean/no-load-context/restart-pending/leak-suspected；
 * `clean` 不等于零残留（可能仍有升级备份目录、可能没跑探针）。
 * 注意：status 保留字符串兜底，宿主新增状态时整份报告仍可解析。
 */
export const ResidueSchema = z.object({
  pluginId: z.string(),
  status: z.enum(['clean', 'no-load-context', 'restart-pending', 'leak-suspected']).or(z.string()),
  /** 是否留有升级备份目录，后端旧版本不带这个字段。 */
  staleBackup: z.boolean().default(false),
  /** 已定位的残留持有源。 */
  leaks: z.array(ResidueLeakSchema).default([]),
  /** 本次诊断逐个探针的检查结果。 */
  probes: z.array(ResidueProbeSchema).default([]),
  /** 未定位到持有源时的可能原因。 */
  suspectedCauses: z.array(z.string()).default([]),
  /** 需要深度取证时的下一步提示。 */
  deepDiagnosisHint: NullableText.optional()
}).loose();
export type Residue = z.infer<typeof ResidueSchema>;
