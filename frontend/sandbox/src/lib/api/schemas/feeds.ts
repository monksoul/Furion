import { z } from 'zod';
import { NullableText } from './shared';

/** 插件包源类型 */
export const FeedSourceKindSchema = z.enum(['http', 'local']);
export type FeedSourceKind = z.infer<typeof FeedSourceKindSchema>;

/** 插件包源 */
export const FeedSourceSchema = z
  .object({
    id: z.string(),
    name: z.string(),
    kind: FeedSourceKindSchema,
    location: z.string(),
    enabled: z.boolean(),
  })
  .loose();
export type FeedSource = z.infer<typeof FeedSourceSchema>;

/** 插件包源清单 */
export const FeedSourceListSchema = z.array(FeedSourceSchema);

/** 源里的插件包版本 */
export const FeedVersionSchema = z
  .object({
    version: z.string(),
    publishedAtUtc: NullableText,
    sha256: NullableText,
    sizeBytes: z.number(),
    yanked: z.boolean(),
    targetFurionVersion: NullableText,
    signed: z.boolean(),
    signer: NullableText,
  })
  .loose();
export type FeedVersion = z.infer<typeof FeedVersionSchema>;

/** 源里的插件包 */
export const FeedPackageSchema = z
  .object({
    sourceId: z.string(),
    sourceName: z.string(),
    pluginId: z.string(),
    name: z.string(),
    description: NullableText,
    author: NullableText,
    license: NullableText,
    tags: z.array(z.string()),
    latestVersion: z.string(),
    versions: z.array(FeedVersionSchema),
    iconUrl: NullableText,
    homepage: NullableText,
    company: NullableText,
    repository: NullableText,
    hasIcon: z.boolean(),
    installed: z.boolean(),
    installedVersion: NullableText,
    upgradeAvailable: z.boolean(),
  })
  .loose();
export type FeedPackage = z.infer<typeof FeedPackageSchema>;

/** 插件包源搜索结果 */
export const FeedPackageListSchema = z.array(FeedPackageSchema);
