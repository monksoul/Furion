import { z } from 'zod';
import { NullableText } from './shared';

/** 宿主时区 */
export const HostTimeZoneSchema = z
  .object({
    id: z.string(),
    displayName: z.string(),
    utcOffset: z.string(),
  })
  .loose();
export type HostTimeZone = z.infer<typeof HostTimeZoneSchema>;

/** 宿主系统信息 */
export const HostSystemInfoSchema = z
  .object({
    operatingSystem: z.string(),
    architecture: z.string(),
    hostName: z.string(),
    is64BitOperatingSystem: z.boolean(),
    environment: z.string(),
    dotNetVersion: z.string(),
    runtime: z.string(),
    runtimeIdentifier: z.string(),
    uptimeSeconds: z.number().nullable(),
    kernelVersion: z.string().nullable(),
    timeZone: HostTimeZoneSchema,
  })
  .loose();
export type HostSystemInfo = z.infer<typeof HostSystemInfoSchema>;

/** 宿主本机地址 */
export const HostLocalAddressSchema = z
  .object({
    address: z.string(),
    family: z.string(),
    interfaceName: z.string(),
    isLoopback: z.boolean(),
  })
  .loose();
export type HostLocalAddress = z.infer<typeof HostLocalAddressSchema>;

/** 宿主应用信息 */
export const HostApplicationInfoSchema = z
  .object({
    version: z.string(),
    processPath: z.string(),
    baseDirectory: z.string(),
    startedAtUtc: z.string(),
    uptimeSeconds: z.number(),
    processId: z.number().int(),
    processCpuUsagePercent: z.number().nullable(),
    processWorkingSetBytes: z.number().nullable(),
    processDiskReadBytesPerSecond: z.number().nullable(),
    processDiskWriteBytesPerSecond: z.number().nullable(),
    localAddresses: z.array(HostLocalAddressSchema),
    listeningAddresses: z.array(z.string()),
    timeZone: HostTimeZoneSchema,
  })
  .loose();
export type HostApplicationInfo = z.infer<typeof HostApplicationInfoSchema>;

/** 宿主磁盘卷 */
export const HostDiskSchema = z
  .object({
    name: z.string(),
    mountPoint: z.string(),
    fileSystem: z.string(),
    driveType: z.string(),
    totalBytes: z.number(),
    usedBytes: z.number(),
    availableBytes: z.number(),
    usagePercent: z.number(),
  })
  .loose();
export type HostDisk = z.infer<typeof HostDiskSchema>;

/** 宿主硬件资源快照 */
export const HostHardwareInfoSchema = z
  .object({
    logicalProcessors: z.number().int(),
    physicalCores: z.number().int().nullable(),
    processCount: z.number().int().nullable(),
    totalMemoryBytes: z.number().nullable(),
    usedMemoryBytes: z.number().nullable(),
    availableMemoryBytes: z.number().nullable(),
    memoryUsagePercent: z.number().nullable(),
    cpuUsagePercent: z.number().nullable(),
    diskReadBytesPerSecond: z.number().nullable(),
    diskWriteBytesPerSecond: z.number().nullable(),
    disks: z.array(HostDiskSchema),
    sampledAtUtc: z.string(),
  })
  .loose();
export type HostHardwareInfo = z.infer<typeof HostHardwareInfoSchema>;

/** 宿主采样趋势点 */
export const HostTrendSampleSchema = z
  .object({
    timestampUtc: z.string(),
    cpuUsagePercent: z.number().nullable(),
    memoryUsagePercent: z.number().nullable(),
    memoryUsedBytes: z.number().nullable(),
    memoryTotalBytes: z.number().nullable(),
  })
  .loose();
export type HostTrendSample = z.infer<typeof HostTrendSampleSchema>;

/** 宿主采样趋势 */
export const HostTrendSchema = z
  .object({
    intervalSeconds: z.number().int(),
    capacity: z.number().int(),
    samples: z.array(HostTrendSampleSchema),
  })
  .loose();
export type HostTrend = z.infer<typeof HostTrendSchema>;

/** 宿主资源快照 */
export const HostMonitorSchema = z
  .object({
    systemInfo: HostSystemInfoSchema,
    applicationInfo: HostApplicationInfoSchema,
    hardware: HostHardwareInfoSchema,
    trend: HostTrendSchema,
  })
  .loose();
export type HostMonitor = z.infer<typeof HostMonitorSchema>;

/** 模块装配步骤行 */
export const ModuleStepSchema = z
  .object({
    index: z.number(),
    moduleTypeName: z.string(),
    assemblyName: z.string(),
    pluginId: NullableText,
    source: z.string(),
    afterTypeNames: z.array(z.string()),
    beforeTypeNames: z.array(z.string()),
  })
  .loose();
export type ModuleStep = z.infer<typeof ModuleStepSchema>;

/** 服务注册记录行 */
export const ServiceRegistrationSchema = z
  .object({
    serviceTypeName: z.string(),
    serviceAssemblyName: z.string(),
    implementationTypeName: NullableText,
    lifetime: z.string(),
    source: z.string(),
    count: z.number(),
  })
  .loose();
export type ServiceRegistration = z.infer<typeof ServiceRegistrationSchema>;

/** 模块装配快照响应 */
export const CompositionSchema = z
  .object({
    modules: z.array(ModuleStepSchema),
    services: z.array(ServiceRegistrationSchema),
  })
  .loose();
export type Composition = z.infer<typeof CompositionSchema>;

/** 宿主垃圾回收结果 */
export const GarbageCollectionResultSchema = z
  .object({
    beforeBytes: z.number(),
    afterBytes: z.number(),
    freedBytes: z.number(),
    durationMilliseconds: z.number(),
  })
  .loose();
export type GarbageCollectionResult = z.infer<typeof GarbageCollectionResultSchema>;
