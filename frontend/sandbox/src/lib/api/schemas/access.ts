import { z } from 'zod';
import { NullableText } from './shared';

/** 访问管理面状态 */
export const AccessStatusSchema = z
  .object({
    available: z.boolean(),
    providerPluginId: NullableText,
  })
  .loose();
export type AccessStatus = z.infer<typeof AccessStatusSchema>;

/** 用户行 */
export const AccessUserSchema = z
  .object({
    id: z.string(),
    username: z.string(),
    displayName: z.string(),
    email: NullableText,
    isEnabled: z.boolean(),
    createdAtUtc: z.string(),
    isProtected: z.boolean(),
  })
  .loose();
export type AccessUser = z.infer<typeof AccessUserSchema>;

/** 角色行 */
export const AccessRoleSchema = z
  .object({
    id: z.string(),
    name: z.string(),
    description: NullableText,
    userCount: z.number(),
    permissionCount: z.number(),
    createdAtUtc: z.string(),
    isProtected: z.boolean(),
  })
  .loose();
export type AccessRole = z.infer<typeof AccessRoleSchema>;

/** 权限声明 */
export const AccessPermissionSchema = z
  .object({
    code: z.string(),
    pluginId: z.string(),
    shortCode: z.string(),
    displayName: z.string(),
    description: NullableText,
  })
  .loose();
export type AccessPermission = z.infer<typeof AccessPermissionSchema>;

/** 新建实体的标识结果 */
export const AccessCreatedSchema = z.object({ id: z.string() }).loose();
export type AccessCreated = z.infer<typeof AccessCreatedSchema>;

/** 标识清单 */
export const AccessIdListSchema = z.array(z.string());
export type AccessIdList = z.infer<typeof AccessIdListSchema>;
