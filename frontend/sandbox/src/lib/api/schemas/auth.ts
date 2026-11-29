import { z } from 'zod';
import { NullableText } from './shared';

/**
 * 引导载荷中的插件前端声明
 *
 * 后端整体序列化清单前端节：path/entry 必有，icon/basePath/cachePolicy 未声明时为 null。
 * 注意：loose 让未来新增字段保留在解析结果里，控制台只读取自己声明过的字段。
 */
export const BootstrapPluginFrontendSchema = z.object({
  path: z.string(),
  entry: z.string(),
  icon: NullableText,
  basePath: NullableText,
  cachePolicy: NullableText
}).loose();
export type BootstrapPluginFrontend = z.infer<typeof BootstrapPluginFrontendSchema>;

/** 引导载荷中的插件前端注册。 */
export const BootstrapPluginSchema = z.object({
  pluginId: z.string(),
  version: z.string(),
  name: z.string(),
  description: NullableText,
  assetsBase: z.string(),
  frontend: BootstrapPluginFrontendSchema
}).loose();

/** 引导载荷。需要认证与 plugins.view；控制台不把它作为登录前置。 */
export const BootstrapSchema = z.object({
  apiPrefix: z.string(),
  brainVersion: z.string(),
  plugins: z.array(BootstrapPluginSchema)
}).loose();
export type Bootstrap = z.infer<typeof BootstrapSchema>;

/** 宿主公布的认证方式。 */
export const AuthProviderSchema = z.object({
  pluginId: z.string(),
  displayName: z.string(),
  supportsChallenge: z.boolean()
});
export type AuthProvider = z.infer<typeof AuthProviderSchema>;

/**
 * 登录与续期返回的令牌对。
 *
 * 宿主新增可选的 `refreshTokenExpiresAtUtc`：签发方不公开时为 null 或缺省。
 * 这是向后兼容的加字段，wire 上既有三个字段名不得改动。
 */
export const TokenPairSchema = z.object({
  accessToken: z.string(),
  refreshToken: z.string(),
  accessTokenExpiresAtUtc: z.string(),
  refreshTokenExpiresAtUtc: z.string().nullable().optional()
});
export type TokenPair = z.infer<typeof TokenPairSchema>;

/** 登录响应。 */
export const LoginResponseSchema = z.object({
  tokens: TokenPairSchema,
  username: z.string(),
  displayName: z.string(),
  roles: z.array(z.string())
});
export type LoginResponse = z.infer<typeof LoginResponseSchema>;

/** 当前用户响应。 */
export const CurrentUserSchema = z.object({
  id: NullableText,
  username: NullableText,
  displayName: NullableText,
  email: NullableText,
  roles: z.array(z.string())
});
export type CurrentUser = z.infer<typeof CurrentUserSchema>;
