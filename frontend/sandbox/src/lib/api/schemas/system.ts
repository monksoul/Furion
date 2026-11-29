import { z } from 'zod';
import type { CurrentUser } from './auth';
import { NullableText } from './shared';

/**
 * 受信作者行。
 *
 * `source` 只有 config（配置静态受信，不可撤销）与 admin（运行时批准）两种；
 * `approvedBy` 对配置来源为 null。
 */
export const TrustedAuthorSchema = z.object({
  fingerprint: z.string(),
  label: NullableText,
  source: z.enum(['config', 'admin']),
  approvedBy: NullableText
}).loose();
export type TrustedAuthor = z.infer<typeof TrustedAuthorSchema>;

/** 受信作者列表；后端返回裸数组。 */
export const TrustedAuthorListSchema = z.array(TrustedAuthorSchema);

/**
 * 批准受信作者请求体。
 *
 * 指纹必须是 64 位十六进制（大小写均可，服务端统一归一化为大写）；label 可省略或为 null。
 */
export const TrustedAuthorApproveRequestSchema = z.object({
  fingerprint: z.string().regex(/^[0-9A-Fa-f]{64}$/),
  label: NullableText.optional()
}).loose();
export type TrustedAuthorApproveRequest = z.infer<typeof TrustedAuthorApproveRequestSchema>;

/** 生命周期操作结果；`state` 只有 completed 与 uninstalling 两个值。 */
export const OperationResultSchema = z.object({
  plugins: z.array(z.string()),
  state: z.enum(['completed', 'uninstalling'])
}).loose();
export type OperationResult = z.infer<typeof OperationResultSchema>;

/** 宿主重启响应；202 表示新实例已拉起，503 表示未拉起。 */
export const RestartResultSchema = z.object({
  restarted: z.boolean(),
  failureReason: NullableText
}).loose();
export type RestartResult = z.infer<typeof RestartResultSchema>;

/**
 * 控制台动作能力
 *
 * 由访问令牌的权限声明派生，与后端权限码一一对应；
 * 字段为 true 只表示“界面允许发起”，最终仍由服务端裁决。
 */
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
  hostRestart: boolean;
}

/** 账户载荷：身份、租户与本控制台可用的权限。 */
export interface Account {
  user: CurrentUser;
  tenantId: string | null;
  sandboxVersion: string;
  permissions: string[];
  capabilities: Capabilities;
}
