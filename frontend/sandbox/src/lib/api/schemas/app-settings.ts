import { z } from 'zod';

/** 应用菜单分组 */
export const AppMenuGroupSchema = z
  .object({
    name: z.string(),
    pluginIds: z.array(z.string()),
  })
  .loose();
export type AppMenuGroup = z.infer<typeof AppMenuGroupSchema>;

/** 应用工作区设置 */
export const AppSettingsSchema = z
  .object({
    pinnedPluginIds: z.array(z.string()),
    groups: z.array(AppMenuGroupSchema),
    ungroupedPluginIds: z.array(z.string()).default([]),
    aliases: z.record(z.string(), z.string()).default({}),
  })
  .loose();
export type AppSettings = z.infer<typeof AppSettingsSchema>;

/** 应用设置写入结果 */
export const AppSettingsWriteSchema = AppSettingsSchema;
export type AppSettingsWrite = z.infer<typeof AppSettingsWriteSchema>;
