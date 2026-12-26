import { z } from 'zod';
import { NullableText } from './shared';

/** 引导载荷中的插件前端声明 */
export const BootstrapPluginFrontendSchema = z
  .object({
    path: z.string(),
    entry: z.string(),
    basePath: NullableText,
    cachePolicy: NullableText,
  })
  .loose();
export type BootstrapPluginFrontend = z.infer<typeof BootstrapPluginFrontendSchema>;

/** 引导载荷中的插件前端注册 */
export const BootstrapPluginSchema = z
  .object({
    pluginId: z.string(),
    version: z.string(),
    name: z.string(),
    description: NullableText,
    assetsBase: z.string(),
    frontend: BootstrapPluginFrontendSchema,
  })
  .loose();

/** 引导载荷。需要认证与 plugins.view */
export const BootstrapSchema = z
  .object({
    apiPrefix: z.string(),
    brainVersion: z.string(),
    plugins: z.array(BootstrapPluginSchema),
  })
  .loose();
export type Bootstrap = z.infer<typeof BootstrapSchema>;

/** 宿主公布的认证方式 */
export const AuthProviderSchema = z
  .object({
    pluginId: z.string(),
    displayName: z.string(),
    supportsChallenge: z.boolean(),
    /** 是否支持首次初始化 */
    supportsSetup: z.boolean().default(false),
  })
  .loose();
export type AuthProvider = z.infer<typeof AuthProviderSchema>;

/** 登录与续期返回的令牌对 */
export const TokenPairSchema = z
  .object({
    accessToken: z.string(),
    refreshToken: z.string(),
    accessTokenExpiresAtUtc: z.string(),
    refreshTokenExpiresAtUtc: z.string().nullable().optional(),
  })
  .loose();
export type TokenPair = z.infer<typeof TokenPairSchema>;

/** 登录响应 */
export const LoginResponseSchema = z
  .object({
    tokens: TokenPairSchema,
    username: z.string(),
    displayName: z.string(),
    roles: z.array(z.string()),
  })
  .loose();
export type LoginResponse = z.infer<typeof LoginResponseSchema>;

/** 当前用户响应 */
export const CurrentUserSchema = z
  .object({
    id: NullableText,
    username: NullableText,
    displayName: NullableText,
    email: NullableText,
    roles: z.array(z.string()),
    mustChangePassword: z.boolean().optional(),
  })
  .loose();
export type CurrentUser = z.infer<typeof CurrentUserSchema>;
