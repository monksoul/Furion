import { z } from 'zod';
import { NullableText } from './shared';

/** 事件行 */
export const EventRowSchema = z
  .object({
    timestampUtc: z.string(),
    pluginId: NullableText,
    targetPluginId: NullableText,
    eventType: z.string(),
    level: z.string(),
    message: z.string(),
    data: NullableText,
  })
  .loose();
export type EventRow = z.infer<typeof EventRowSchema>;

/** 事件分页响应 */
export const EventListSchema = z
  .object({
    items: z.array(EventRowSchema),
    total: z.number(),
    page: z.number(),
    pageSize: z.number(),
    plugins: z.array(z.string()),
    captureEnabled: z.boolean(),
  })
  .loose();
export type EventList = z.infer<typeof EventListSchema>;

/** 日志行 */
export const LogRowSchema = z
  .object({
    timestampUtc: z.string(),
    level: z.string(),
    category: z.string(),
    message: z.string(),
    exception: NullableText,
  })
  .loose();
export type LogRow = z.infer<typeof LogRowSchema>;

/** 日志分页响应 */
export const LogListSchema = z
  .object({
    items: z.array(LogRowSchema),
    total: z.number(),
    page: z.number(),
    pageSize: z.number(),
  })
  .loose();
export type LogList = z.infer<typeof LogListSchema>;

/** 事件投递指标 */
export const MetricsSchema = z
  .object({
    eventDelivery: z
      .object({
        published: z.number(),
        delivered: z.number(),
        failed: z.number(),
        canceled: z.number(),
        handlers: z.number(),
        partitions: z.number(),
      })
      .loose(),
    buffers: z.object({ events: z.number(), logs: z.number() }).loose(),
    watchdog: z.object({ timeouts: z.number(), activeGuards: z.number() }).loose(),
  })
  .loose();
export type Metrics = z.infer<typeof MetricsSchema>;

/** 看门狗超时明细行 */
export const WatchdogTimeoutSchema = z
  .object({
    pluginId: z.string(),
    phase: z.string(),
    timeoutMs: z.number(),
    elapsedMs: z.number(),
    disposition: z.string(),
    resourcesReleased: z.boolean(),
    timestampUtc: z.string(),
  })
  .loose();
export type WatchdogTimeout = z.infer<typeof WatchdogTimeoutSchema>;

/** 看门狗执行中守卫行 */
export const WatchdogGuardSchema = z
  .object({
    pluginId: z.string(),
    phase: z.string(),
    scope: z.string(),
    startedAtUtc: z.string(),
    deadlineUtc: z.string(),
  })
  .loose();
export type WatchdogGuard = z.infer<typeof WatchdogGuardSchema>;

/** 看门狗明细响应 */
export const WatchdogSchema = z
  .object({
    timeouts: z.array(WatchdogTimeoutSchema).optional(),
    guards: z.array(WatchdogGuardSchema).optional(),
  })
  .loose();
export type Watchdog = z.infer<typeof WatchdogSchema>;

/** 发现汇总 */
export const DiscoverySummarySchema = z
  .object({
    total: z.number(),
    active: z.number(),
    superseded: z.number(),
    failed: z.number(),
    generatedAtUtc: z.string(),
  })
  .loose();

/** 发现记录行 */
export const DiscoveryRecordSchema = z
  .object({
    pluginId: z.string(),
    family: z.string(),
    contractTypeName: NullableText,
    implementationTypeName: z.string(),
    sourceAssembly: z.string(),
    declarationKind: z.string(),
    status: z.string(),
    failureCode: NullableText,
    timestampUtc: z.string(),
  })
  .loose();

/** 发现响应 */
export const DiscoverySchema = z
  .object({
    summary: DiscoverySummarySchema,
    items: z.array(DiscoveryRecordSchema),
    plugins: z.array(z.string()).optional(),
  })
  .loose();
export type Discovery = z.infer<typeof DiscoverySchema>;
