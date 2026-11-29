import { z } from 'zod';
import { NullableText } from './shared';

/**
 * 插件健康报告中的一项检查。
 *
 * `kernel` 为真表示大脑内置检查项，不是插件自检结果；
 * `status` 是宿主健康状态的小写标识（healthy/degraded/unhealthy）。
 */
export const HealthCheckSchema = z.object({
  name: z.string(),
  status: z.string(),
  description: NullableText,
  durationMs: z.number(),
  kernel: z.boolean()
}).loose();
export type HealthCheck = z.infer<typeof HealthCheckSchema>;

/** 宿主健康检查项；宿主健康项没有 `kernel` 标记。 */
export const HostHealthCheckSchema = z.object({
  name: z.string(),
  status: z.string(),
  durationMs: z.number(),
  description: NullableText
}).loose();
export type HostHealthCheck = z.infer<typeof HostHealthCheckSchema>;

/** 宿主健康响应；耗时单位为毫秒。 */
export const HostHealthSchema = z.object({
  status: z.string(),
  totalDurationMs: z.number(),
  checks: z.array(HostHealthCheckSchema)
}).loose();
export type HostHealth = z.infer<typeof HostHealthSchema>;

/** 插件健康响应；每次查询实时评估。 */
export const PluginHealthSchema = z.object({
  pluginId: z.string(),
  status: z.string(),
  checkedAtUtc: z.string(),
  checks: z.array(HealthCheckSchema)
}).loose();
export type PluginHealth = z.infer<typeof PluginHealthSchema>;

/** 插件健康列表响应。 */
export const PluginHealthListSchema = z.object({ items: z.array(PluginHealthSchema) }).loose();
export type PluginHealthList = z.infer<typeof PluginHealthListSchema>;
