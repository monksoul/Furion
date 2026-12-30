import { z } from 'zod';

/** 脚本插入位置 */
export const FrontendScriptPlacementSchema = z.enum(['head', 'body']);
export type FrontendScriptPlacement = z.infer<typeof FrontendScriptPlacementSchema>;

/** 单条前端脚本注入项 */
export const FrontendScriptItemSchema = z
  .object({
    title: z.string().nullable(),
    targetPluginId: z.string().nullable(),
    placement: FrontendScriptPlacementSchema,
    content: z.string(),
  })
  .loose();
export type FrontendScriptItem = z.infer<typeof FrontendScriptItemSchema>;

/** 前端脚本注入项列表 */
export const FrontendScriptItemsSchema = z.array(FrontendScriptItemSchema);

/** 前端脚本注入读取结果 */
export const FrontendScriptsSchema = z
  .object({
    items: z.array(FrontendScriptItemSchema),
    storage: z.enum(['file', 'memory']),
  })
  .loose();
export type FrontendScripts = z.infer<typeof FrontendScriptsSchema>;

/** 前端脚本注入写入结果 */
export const FrontendScriptsWriteSchema = z
  .object({
    changed: z.boolean(),
    changedKeys: z.number(),
  })
  .loose();
export type FrontendScriptsWrite = z.infer<typeof FrontendScriptsWriteSchema>;
