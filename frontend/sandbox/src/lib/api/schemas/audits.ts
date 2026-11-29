import { z } from 'zod';
import { NullableText } from './shared';

/**
 * 管理动作审计结果。
 *
 * 宿主只写这三个值；审计只记录非 GET 请求，成功、拒绝与失败各落一条。
 */
export const AuditOutcomeSchema = z.enum(['Succeeded', 'Denied', 'Faulted']);
export type AuditOutcome = z.infer<typeof AuditOutcomeSchema>;

/**
 * 管理动作审计记录。
 *
 * `target` 取路由值 id/fingerprint/key 的第一个非空，可能为 null；
 * `requestId` 取请求追踪标识，缺失时后端写 null；
 * `statusCode` 可能不等于最终响应状态码（动作抛异常时审计先按 500 落盘）。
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

/** 审计查询响应；后端返回从新到旧的裸数组，不分页。 */
export const AuditEntryListSchema = z.array(AuditEntrySchema);
export type AuditEntryList = z.infer<typeof AuditEntryListSchema>;
