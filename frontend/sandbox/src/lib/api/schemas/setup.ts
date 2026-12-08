import { z } from 'zod';

/** 首次初始化状态响应 */
export const SetupStatusSchema = z
  .object({
    initialized: z.boolean(),
    setupRequired: z.boolean(),
    setupAvailable: z.boolean(),
  })
  .loose();
export type SetupStatus = z.infer<typeof SetupStatusSchema>;

/** 首次初始化请求 */
export interface SetupInitializeRequest {
  /** 初始化令牌 */
  token: string;
  /** 管理员用户名 */
  username: string;
  /** 管理员显示名 */
  displayName?: string;
  /** 管理员口令 */
  password: string;
}

/** 首次初始化成功响应 */
export const SetupInitializeResponseSchema = z
  .object({
    userId: z.number().int(),
    username: z.string(),
  })
  .loose();
export type SetupInitializeResult = z.infer<typeof SetupInitializeResponseSchema>;
