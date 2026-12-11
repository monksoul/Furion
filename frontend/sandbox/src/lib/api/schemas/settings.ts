import { z } from 'zod';
import { NullableText } from './shared';

/** 配置项。机密值始终由服务端打码 */
export const SettingsEntrySchema = z
  .object({
    key: z.string(),
    value: NullableText,
    provider: z.string(),
    isSecret: z.boolean(),
    /** 是否被更高优先级的来源覆盖，旧宿主缺省时按未覆盖处理 */
    isOverridden: z.boolean().optional(),
    /** 配置来源，旧宿主缺省时为空 */
    origin: NullableText.optional(),
  })
  .loose();
export type SettingsEntry = z.infer<typeof SettingsEntrySchema>;

/** 配置响应 */
export const SettingsSchema = z
  .object({
    entries: z.array(SettingsEntrySchema),
    storage: z.enum(['file', 'memory']),
  })
  .loose();
export type Settings = z.infer<typeof SettingsSchema>;

/** 配置写入结果 */
export const SettingsWriteSchema = z
  .object({
    key: z.string(),
    changed: z.boolean(),
    note: z.string(),
  })
  .loose();
export type SettingsWrite = z.infer<typeof SettingsWriteSchema>;

/** 配置写入请求体 */
export const SettingsWriteRequestSchema = z
  .object({ value: z.string().nullable(), isSecret: z.boolean().optional() })
  .loose();
export type SettingsWriteRequest = z.infer<typeof SettingsWriteRequestSchema>;
