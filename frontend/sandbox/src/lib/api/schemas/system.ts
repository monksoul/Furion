import { z } from 'zod';
import type { CurrentUser } from './auth';
import { NullableText } from './shared';

/** 受信作者行 */
export const TrustedAuthorSchema = z
  .object({
    fingerprint: z.string(),
    label: NullableText,
    source: z.enum(['config', 'admin']),
    approvedBy: NullableText,
  })
  .loose();
export type TrustedAuthor = z.infer<typeof TrustedAuthorSchema>;

/** 受信作者列表 */
export const TrustedAuthorListSchema = z.array(TrustedAuthorSchema);

/** 批准受信作者请求体 */
export const TrustedAuthorApproveRequestSchema = z
  .object({
    fingerprint: z.string().regex(/^[0-9A-Fa-f]{64}$/),
    label: NullableText.optional(),
  })
  .loose();
export type TrustedAuthorApproveRequest = z.infer<typeof TrustedAuthorApproveRequestSchema>;

/** 生命周期操作结果 */
export const OperationResultSchema = z
  .object({
    plugins: z.array(z.string()),
    state: z.enum(['completed', 'uninstalling']),
  })
  .loose();
export type OperationResult = z.infer<typeof OperationResultSchema>;

/** 宿主重启响应 */
export const RestartResultSchema = z
  .object({
    restarted: z.boolean(),
    failureReason: NullableText,
    handoverCommitted: z.boolean().optional(),
    code: NullableText.optional(),
  })
  .loose();
export type RestartResult = z.infer<typeof RestartResultSchema>;

/** 控制台动作能力 */
export interface Capabilities {
  pluginsView: boolean;
  pluginsInstall: boolean;
  pluginsUpgrade: boolean;
  pluginsEnable: boolean;
  pluginsDisable: boolean;
  pluginsReload: boolean;
  pluginsUninstall: boolean;
  pluginsTrust: boolean;
  pluginsManage: boolean;
  healthView: boolean;
  observabilityView: boolean;
  settingsView: boolean;
  settingsManage: boolean;
  hostView: boolean;
  hostRestart: boolean;
  hostCollectGarbage: boolean;
  accessView: boolean;
  accessManage: boolean;
  auditsView: boolean;
}

/** 账户载荷 */
export interface Account {
  user: CurrentUser;
  tenantId: string | null;
  sandboxVersion: string;
  permissions: string[];
  /** 是否必须先修改口令 */
  mustChangePassword: boolean;
  capabilities: Capabilities;
  /** 令牌声明了管理权限、但宿主拒绝引导探测时为 true */
  managingBlocked: boolean;
}
