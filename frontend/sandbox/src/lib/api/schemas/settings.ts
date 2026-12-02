import { z } from 'zod';
import { NullableText } from './shared';

/** 配置项。机密值始终由服务端打码 */
export const SettingsEntrySchema = z.object({
  key: z.string(),
  value: NullableText,
  provider: z.string(),
  isSecret: z.boolean()
}).loose();
export type SettingsEntry = z.infer<typeof SettingsEntrySchema>;

/** 配置响应；`storage` 只有 file 与 memory 两种形态 */
export const SettingsSchema = z.object({
  entries: z.array(SettingsEntrySchema),
  storage: z.enum(['file', 'memory'])
}).loose();
export type Settings = z.infer<typeof SettingsSchema>;

/** 配置写入结果；`changed` 为 false 时值未变化；`note` 是后端英文备注 */
export const SettingsWriteSchema = z.object({
  key: z.string(),
  changed: z.boolean(),
  note: z.string()
}).loose();
export type SettingsWrite = z.infer<typeof SettingsWriteSchema>;

/**
 * 配置写入请求体
 *
 * `value` 为字符串或 null；null 删除该键；数字、布尔与对象不合法
 */
export const SettingsWriteRequestSchema = z.object({ value: z.string().nullable() }).loose();
export type SettingsWriteRequest = z.infer<typeof SettingsWriteRequestSchema>;
