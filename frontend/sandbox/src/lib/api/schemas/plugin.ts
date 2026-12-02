import { z } from 'zod';
import { NullableText } from './shared';

/**
 * 运行面报告的插件生命周期状态
 *
 * 未识别状态为 `unknown`
 */
export const PluginStateSchema = z.enum(['unknown', 'installed', 'enabled', 'disabled', 'failed']);
export type PluginState = z.infer<typeof PluginStateSchema>;

/** 插件来源 */
export const PluginSourceSchema = z.enum(['installed', 'developer']);
export type PluginSource = z.infer<typeof PluginSourceSchema>;

/**
 * 插件挂载槽位
 *
 * 宿主 `FurionPluginMountSlot` 含 `Unknown = 0`
 */
export const PluginSlotSchema = z.enum(['unknown', 'plugin', 'admin', 'root', 'fixed']);
export type PluginSlot = z.infer<typeof PluginSlotSchema>;

/**
 * 未筛选插件列表中的一行
 *
 * `publicPath` 未启用或无法解析时为 null
 */
export const PluginRowSchema = z.object({
  pluginId: z.string(),
  name: z.string(),
  version: z.string(),
  state: PluginStateSchema,
  source: PluginSourceSchema,
  slot: PluginSlotSchema,
  system: z.boolean(),
  iconUrl: NullableText,
  publicPath: NullableText
}).loose();
export type PluginRow = z.infer<typeof PluginRowSchema>;

/** 插件列表响应 */
export const PluginListSchema = z.object({ items: z.array(PluginRowSchema) }).loose();
export type PluginList = z.infer<typeof PluginListSchema>;

/** 详情响应中的插件身份块 */
export const PluginIdentitySchema = z.object({
  pluginId: z.string(),
  name: z.string(),
  version: z.string(),
  state: PluginStateSchema,
  source: PluginSourceSchema,
  failure: NullableText
}).loose();

/** 详情响应中的插件简介块 */
export const PluginAboutSchema = z.object({
  description: NullableText,
  author: NullableText,
  company: NullableText,
  contactEmail: NullableText,
  contactUrl: NullableText,
  license: NullableText,
  repository: NullableText,
  targetFurionVersion: NullableText,
  iconUrl: NullableText,
  homepage: NullableText
}).loose();

/**
 * 详情响应中的插件部署块
 *
 * `shape` 取 `inProcess`、`process` 或 `frontend`，字段保留字符串类型
 */
export const PluginDeploymentSchema = z.object({
  shape: z.string(),
  slot: PluginSlotSchema,
  entry: NullableText,
  system: z.boolean(),
  hasFrontend: z.boolean(),
  hasProcess: z.boolean(),
  targetFrameworks: z.array(z.string()),
  sharedContracts: z.array(z.string())
}).loose();

/** 插件依赖条目 */
export const PluginDependencySchema = z.object({
  id: z.string(),
  constraint: z.string()
}).loose();

/** 插件端点条目 */
export const PluginEndpointSchema = z.object({
  method: z.string(),
  path: z.string(),
  permission: NullableText,
  anonymous: z.boolean()
}).loose();

/** 插件签名块；`signedAt` 为带时区偏移的 ISO 8601 时间，未签名时为 null */
export const PluginSignatureSchema = z.object({
  signed: z.boolean(),
  signer: NullableText,
  fingerprint: NullableText,
  signedAt: NullableText
}).loose();

/** 插件许可块 */
export const PluginLicensingSchema = z.object({ required: z.boolean() }).loose();

/**
 * 插件根目录文档
 *
 * 只有详情端点返回；单文件上限 256KB；未给出时为 null
 */
export const PluginDocumentsSchema = z.object({
  readme: NullableText,
  license: NullableText,
  changelog: NullableText
}).loose();
export type PluginDocuments = z.infer<typeof PluginDocumentsSchema>;

/**
 * 完整插件详情
 *
 * `nugetPackages` 的 JSON 名固定为 `nugetPackages`；`licensing` 与 `documents` 可为 null
 */
export const PluginDetailSchema = z.object({
  identity: PluginIdentitySchema,
  about: PluginAboutSchema,
  deployment: PluginDeploymentSchema,
  dependencies: z.array(PluginDependencySchema),
  nugetPackages: z.record(z.string(), z.string()),
  endpoints: z.array(PluginEndpointSchema),
  signature: PluginSignatureSchema,
  licensing: PluginLicensingSchema.nullable(),
  /** 旧宿主可能缺省，缺省按 null 处理 */
  documents: PluginDocumentsSchema.nullable().default(null)
}).loose();
export type PluginDetail = z.infer<typeof PluginDetailSchema>;
