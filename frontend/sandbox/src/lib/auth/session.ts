import { getApiBase, apiUrl } from '@/lib/api/base';
import { SESSION_KEYS } from '@/lib/constants';
import { TokenPairSchema, type TokenPair } from '@/lib/api/schemas';
import { readStorage, writeStorage } from '@/lib/auth/session-storage';
import { withRefreshLock } from '@/lib/auth/session-lock';

let accessToken: string | null = null;
let accessTokenExpiresAt = 0;
let refreshPromise: Promise<RenewalOutcome> | null = null;

/** 刷新令牌无法恢复会话时发出的事件 */
export const SESSION_EXPIRED_EVENT = 'furion:session-expired';

/**
 * 换新访问令牌的结果
 *
 * renewed：已有可用令牌；rejected：刷新令牌被拒且已清除会话；
 * transient：网络或服务暂时不可用，会话保留
 */
export type RenewalOutcome = 'renewed' | 'rejected' | 'transient';

/** 当前内存中的访问令牌，不写入本地存储 */
export function getAccessToken(): string | null {
  return accessToken;
}

/** 登录时记住的认证方式插件标识 */
export function getProvider(): string | null {
  return readStorage(SESSION_KEYS.provider);
}

/** 当前浏览器会话是否保存了刷新令牌 */
export function hasRefreshToken(): boolean {
  return (readStorage(SESSION_KEYS.refreshToken) ?? '').length > 0;
}

/** 刷新令牌到期时刻（ISO 字符串） */
let refreshTokenExpiresAtUtc: string | null = null;

/**
 * 保存新签发的令牌对
 *
 * @param tokens 访问令牌、刷新令牌与到期时间
 * @param provider 签发令牌的认证方式插件标识，省略时不覆盖已保存的值
 */
export function applyTokens(tokens: TokenPair, provider?: string): void {
  accessToken = tokens.accessToken;
  accessTokenExpiresAt = Date.parse(tokens.accessTokenExpiresAtUtc);
  refreshTokenExpiresAtUtc = tokens.refreshTokenExpiresAtUtc ?? null;
  writeStorage(SESSION_KEYS.refreshToken, tokens.refreshToken);
  writeStorage(SESSION_KEYS.refreshTokenExpiresAt, refreshTokenExpiresAtUtc);
  if (provider !== undefined) writeStorage(SESSION_KEYS.provider, provider);
}

/** 刷新令牌到期时刻；签发方不公开或尚未取得时为 null */
export function getRefreshTokenExpiresAt(): string | null {
  if (refreshTokenExpiresAtUtc !== null) return refreshTokenExpiresAtUtc;
  return readStorage(SESSION_KEYS.refreshTokenExpiresAt);
}

/** 清除内存与本地存储中的会话 */
export function clearSession(): void {
  accessToken = null;
  accessTokenExpiresAt = 0;
  refreshTokenExpiresAtUtc = null;
  writeStorage(SESSION_KEYS.refreshToken, null);
  writeStorage(SESSION_KEYS.refreshTokenExpiresAt, null);
  writeStorage(SESSION_KEYS.provider, null);
}

/** 清除会话并通知应用会话已无法续期 */
export function expireSession(): void {
  clearSession();
  if (typeof window !== 'undefined') {
    try {
      window.sessionStorage.setItem(SESSION_KEYS.flash, 'auth.sessionExpired');
    } catch {
      // 会话存储不可用时只丢失登录页提示
    }
    window.dispatchEvent(new Event(SESSION_EXPIRED_EVENT));
  }
}

/** 访问令牌是否缺失或距到期不足 30 秒 */
export function accessTokenNeedsRefresh(): boolean {
  return accessToken === null || accessTokenExpiresAt - Date.now() < 30_000;
}

/**
 * 用刷新令牌换一对新令牌
 *
 * 刷新令牌一次性轮换；存储里出现新值时用新值重试一次
 */
async function requestRefresh(): Promise<RenewalOutcome> {
  const provider = readStorage(SESSION_KEYS.provider);
  let refreshToken = readStorage(SESSION_KEYS.refreshToken);
  if (provider === null || provider === '' || refreshToken === null || refreshToken === '') {
    return 'rejected';
  }

  try {
    for (let attempt = 0; attempt < 2; attempt++) {
      const response = await fetch(apiUrl('auth/' + encodeURIComponent(provider) + '/refresh', getApiBase()), {
        method: 'POST',
        headers: { 'Content-Type': 'application/json', Accept: 'application/json' },
        body: JSON.stringify({ refreshToken }),
        credentials: 'same-origin',
        cache: 'no-store'
      });
      if (response.ok) {
        const parsed = TokenPairSchema.safeParse(await response.json());
        if (!parsed.success) {
          clearSession();
          return 'rejected';
        }
        applyTokens(parsed.data);
        return 'renewed';
      }
      if (response.status === 400 || response.status === 401 || response.status === 404) {
        const latest = readStorage(SESSION_KEYS.refreshToken);
        if (attempt === 0 && latest !== null && latest !== refreshToken) {
          refreshToken = latest;
          continue;
        }
        clearSession();
        return 'rejected';
      }
      return 'transient';
    }

    clearSession();
    return 'rejected';
  } catch {
    return 'transient';
  }
}

/**
 * 换新访问令牌，并发调用共享同一次刷新
 *
 * @param force 为 true 时忽略到期时间强制换新
 * @returns 换新结果；rejected 已清除会话，transient 保留会话
 */
export function renewAccessToken(force = false): Promise<RenewalOutcome> {
  if (!force && accessToken !== null && !accessTokenNeedsRefresh()) {
    return Promise.resolve('renewed');
  }
  if (refreshPromise !== null) {
    return refreshPromise;
  }
  refreshPromise = withRefreshLock(requestRefresh).finally(() => {
    refreshPromise = null;
  });
  return refreshPromise;
}

