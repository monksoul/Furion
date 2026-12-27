import { z } from 'zod';
import { NullableText } from './shared';

/** 运行面报告的插件生命周期状态 */
export const PluginStateSchema = z.enum(['unknown', 'installed', 'enabled', 'disabled', 'failed']);
export type PluginState = z.infer<typeof PluginStateSchema>;

/** 插件来源 */
export const PluginSourceSchema = z.enum(['installed', 'developer']);
export type PluginSource = z.infer<typeof PluginSourceSchema>;

/** 插件挂载槽位 */
export const PluginSlotSchema = z.enum(['unknown', 'plugin', 'admin', 'root', 'fixed']);
export type PluginSlot = z.infer<typeof PluginSlotSchema>;

/** 插件形状 */
export const PluginShapeSchema = z.enum(['unknown', 'inProcess', 'process', 'frontend']);
export type PluginShape = z.infer<typeof PluginShapeSchema>;

/** 插件是否读得到宿主侧配置节 */
export function readsHostConfiguration(shape: PluginShape | undefined): boolean {
  return shape === 'inProcess';
}

/** 作者信任状态 */
export const PluginTrustStatusSchema = z.enum(['unsigned', 'trusted', 'untrusted', 'unknown']);
export type PluginTrustStatus = z.infer<typeof PluginTrustStatusSchema>;

/** 未筛选插件列表中的一行 */
export const PluginRowSchema = z
  .object({
    pluginId: z.string(),
    name: z.string(),
    version: z.string(),
    state: PluginStateSchema,
    source: PluginSourceSchema,
    slot: PluginSlotSchema,
    shape: PluginShapeSchema,
    system: z.boolean(),
    iconUrl: NullableText,
    publicPath: NullableText,
    dependents: z.array(z.string()).optional(),
    tags: z.array(z.string()).optional(),
    installedAtUtc: NullableText.optional(),
  })
  .loose();
export type PluginRow = z.infer<typeof PluginRowSchema>;

/** 插件列表响应 */
export const PluginListSchema = z.object({ items: z.array(PluginRowSchema) }).loose();
export type PluginList = z.infer<typeof PluginListSchema>;

/** 详情响应中的插件身份块 */
export const PluginIdentitySchema = z
  .object({
    pluginId: z.string(),
    name: z.string(),
    version: z.string(),
    state: PluginStateSchema,
    source: PluginSourceSchema,
    failure: NullableText,
    trustStatus: PluginTrustStatusSchema.optional(),
    installedAtUtc: NullableText.optional(),
  })
  .loose();

/** 详情响应中的插件简介块 */
export const PluginAboutSchema = z
  .object({
    description: NullableText,
    author: NullableText,
    company: NullableText,
    contactEmail: NullableText,
    contactUrl: NullableText,
    license: NullableText,
    repository: NullableText,
    targetFurionVersion: NullableText,
    iconUrl: NullableText,
    homepage: NullableText,
    tags: z.array(z.string()).optional(),
  })
  .loose();

/** 详情响应中的插件部署块 */
export const PluginDeploymentSchema = z
  .object({
    shape: PluginShapeSchema,
    slot: PluginSlotSchema,
    entry: NullableText,
    system: z.boolean(),
    hasFrontend: z.boolean(),
    hasProcess: z.boolean(),
    targetFrameworks: z.array(z.string()),
    sharedContracts: z.array(z.string()),
    hostAssemblies: z.array(z.string()),
    administrationContracts: z.array(z.string()).optional(),
    home: NullableText.optional(),
  })
  .loose();

/** 插件依赖条目 */
export const PluginDependencySchema = z
  .object({
    id: z.string(),
    constraint: z.string(),
  })
  .loose();

/** 插件端点条目 */
export const PluginEndpointSchema = z
  .object({
    method: z.string(),
    path: z.string(),
    permission: NullableText,
    anonymous: z.boolean(),
    description: NullableText.optional(),
    integrity: NullableText.optional(),
    interopOnly: z.boolean().optional(),
    interopCallers: z.array(z.string()).optional(),
    realms: z.array(z.string()).optional(),
  })
  .loose();

/** 插件签名块 */
export const PluginSignatureSchema = z
  .object({
    signed: z.boolean(),
    signer: NullableText,
    fingerprint: NullableText,
    signedAt: NullableText,
  })
  .loose();

/** 插件许可块 */
export const PluginLicensingSchema = z.object({ required: z.boolean() }).loose();

/** 插件根目录文档 */
export const PluginDocumentsSchema = z
  .object({
    readme: NullableText,
    license: NullableText,
    changelog: NullableText,
  })
  .loose();
export type PluginDocuments = z.infer<typeof PluginDocumentsSchema>;

/** 完整插件详情 */
export const PluginDetailSchema = z
  .object({
    identity: PluginIdentitySchema,
    about: PluginAboutSchema,
    deployment: PluginDeploymentSchema,
    dependencies: z.array(PluginDependencySchema),
    nugetPackages: z.record(z.string(), z.string()),
    endpoints: z.array(PluginEndpointSchema),
    signature: PluginSignatureSchema,
    licensing: PluginLicensingSchema.nullable(),
    documents: PluginDocumentsSchema.nullable().default(null),
    dependents: z.array(z.string()).optional(),
  })
  .loose();
export type PluginDetail = z.infer<typeof PluginDetailSchema>;

/** 插件清单文件 */
export const PluginManifestDocumentSchema = z
  .object({
    fileName: z.string(),
    culture: NullableText,
    content: z.string(),
  })
  .loose();
export type PluginManifestDocument = z.infer<typeof PluginManifestDocumentSchema>;

/** 插件清单文件集合 */
export const PluginManifestSchema = z
  .object({
    pluginId: z.string(),
    documents: z.array(PluginManifestDocumentSchema),
  })
  .loose();
export type PluginManifest = z.infer<typeof PluginManifestSchema>;

/** 进程型插件运行信息 */
export const PluginProcessSchema = z
  .object({
    pluginId: z.string(),
    processId: z.number().int(),
    startedAtUtc: z.string(),
    uptimeSeconds: z.number(),
    cpuUsagePercent: z.number().nullable(),
    workingSetBytes: z.number(),
    diskReadBytesPerSecond: z.number().nullable(),
    diskWriteBytesPerSecond: z.number().nullable(),
  })
  .loose();
export type PluginProcess = z.infer<typeof PluginProcessSchema>;
