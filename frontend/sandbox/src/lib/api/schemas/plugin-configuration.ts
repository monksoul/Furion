import { z } from 'zod';

/** 插件配置节文档 */
export const PluginConfigurationSchema = z
  .object({
    pluginId: z.string(),
    json: z.string(),
    secretKeys: z.array(z.string()),
    storage: z.enum(['file', 'memory']),
  })
  .loose();
export type PluginConfiguration = z.infer<typeof PluginConfigurationSchema>;

/** 插件配置节写入结果 */
export const PluginConfigurationWriteSchema = z
  .object({
    pluginId: z.string(),
    changed: z.boolean(),
  })
  .loose();
export type PluginConfigurationWrite = z.infer<typeof PluginConfigurationWriteSchema>;
