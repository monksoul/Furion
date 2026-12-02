import { z } from 'zod';
import { NullableText } from './shared';

/**
 * 管理动作审计结果
 *
 * 取值为 Succeeded/Denied/Faulted；保留字符串类型以接受新值
 */
export const AuditOutcomeSchema = z.string();
export type AuditOutcome = z.infer<typeof AuditOutcomeSchema>;

/**
 * 管理动作审计记录
 *
 * `target` 为 id/fingerprint/key 的第一个非空值；`statusCode` 可能不是最终响应状态码
 */
export const AuditEntrySchema = z.object({
  timestampUtc: z.string(),
  operator: z.string(),
  action: z.string(),
  target: NullableText,
  outcome: AuditOutcomeSchema,
  statusCode: z.number().int(),
  requestId: NullableText
}).loose();
export type AuditEntry = z.infer<typeof AuditEntrySchema>;

/** 审计查询响应；后端返回从新到旧的裸数组，不分页 */
export const AuditEntryListSchema = z.array(AuditEntrySchema);
export type AuditEntryList = z.infer<typeof AuditEntryListSchema>;
