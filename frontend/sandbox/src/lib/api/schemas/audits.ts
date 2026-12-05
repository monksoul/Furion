import { z } from 'zod';
import { NullableText } from './shared';

/** 管理动作审计结果 */
export const AuditOutcomeSchema = z.string();
export type AuditOutcome = z.infer<typeof AuditOutcomeSchema>;

/** 管理动作审计记录 */
export const AuditEntrySchema = z
  .object({
    timestampUtc: z.string(),
    operator: z.string(),
    action: z.string(),
    target: NullableText,
    outcome: AuditOutcomeSchema,
    statusCode: z.number().int(),
    requestId: NullableText,
  })
  .loose();
export type AuditEntry = z.infer<typeof AuditEntrySchema>;

/** 审计查询响应 */
export const AuditEntryListSchema = z.array(AuditEntrySchema);
export type AuditEntryList = z.infer<typeof AuditEntryListSchema>;
