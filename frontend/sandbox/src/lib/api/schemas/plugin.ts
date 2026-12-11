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
    system: z.boolean(),
    iconUrl: NullableText,
    publicPath: NullableText,
    dependents: z.array(z.string()).optional(),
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
    /** 旧宿主缺省时按未知处理 */
    trustStatus: PluginTrustStatusSchema.optional(),
    /** 旧宿主缺省时为空 */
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
  })
  .loose();

/** 详情响应中的插件部署块 */
export const PluginDeploymentSchema = z
  .object({
    shape: z.string(),
    slot: PluginSlotSchema,
    entry: NullableText,
    system: z.boolean(),
    hasFrontend: z.boolean(),
    hasProcess: z.boolean(),
    targetFrameworks: z.array(z.string()),
    sharedContracts: z.array(z.string()),
    /** 旧宿主缺省时为空 */
    administrationContracts: z.array(z.string()).optional(),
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
    /** 旧宿主缺省时为空 */
    description: NullableText.optional(),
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
    /** 旧宿主可能缺省 */
    documents: PluginDocumentsSchema.nullable().default(null),
    /** 依赖当前插件的插件标识清单，旧宿主可能缺省 */
    dependents: z.array(z.string()).optional(),
  })
  .loose();
export type PluginDetail = z.infer<typeof PluginDetailSchema>;
