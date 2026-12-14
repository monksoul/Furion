import { z } from 'zod';
import { NullableText } from './shared';

/** 插件健康报告中的一项检查 */
export const HealthCheckSchema = z
  .object({
    name: z.string(),
    status: z.string(),
    description: NullableText,
    durationMs: z.number(),
    kernel: z.boolean(),
    skipped: z.boolean().optional(),
  })
  .loose();
export type HealthCheck = z.infer<typeof HealthCheckSchema>;

/** 宿主健康检查项 */
export const HostHealthCheckSchema = z
  .object({
    name: z.string(),
    status: z.string(),
    durationMs: z.number(),
    description: NullableText,
  })
  .loose();
export type HostHealthCheck = z.infer<typeof HostHealthCheckSchema>;

/** 宿主健康响应 */
export const HostHealthSchema = z
  .object({
    instanceId: NullableText.optional(),
    startedAtUtc: NullableText.optional(),
    status: z.string(),
    totalDurationMs: z.number(),
    checks: z.array(HostHealthCheckSchema),
  })
  .loose();
export type HostHealth = z.infer<typeof HostHealthSchema>;

/** 插件健康响应 */
export const PluginHealthSchema = z
  .object({
    pluginId: z.string(),
    status: z.string(),
    checkedAtUtc: z.string(),
    checks: z.array(HealthCheckSchema),
  })
  .loose();
export type PluginHealth = z.infer<typeof PluginHealthSchema>;

/** 插件健康列表响应 */
export const PluginHealthListSchema = z.object({ items: z.array(PluginHealthSchema) }).loose();
export type PluginHealthList = z.infer<typeof PluginHealthListSchema>;
