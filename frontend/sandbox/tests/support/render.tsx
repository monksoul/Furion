import type { ReactNode } from 'react';
import { render, type RenderResult } from '@testing-library/react';
import { NextIntlClientProvider } from 'next-intl';
import { SWRConfig } from 'swr';
import { LayerProvider } from '@astryxdesign/core/Layer';
import zhCN from '../../messages/zh-CN.json';
import en from '../../messages/en.json';
import { applyTokens, clearSession } from '@/lib/auth/session';
import type { Account, Capabilities } from '@/lib/api/schemas';
import { useSession } from '@/stores/session';

/** 组件测试共享的固定时刻，避免依赖真实时钟。 */
export const NOW_UTC = '2026-01-02T03:04:05Z';

/** 控制台全部能力；单个用例按需覆盖。 */
export const ALL_CAPABILITIES: Capabilities = {
  pluginsView: true,
  pluginsInstall: true,
  pluginsUpgrade: true,
  pluginsEnable: true,
  pluginsDisable: true,
  pluginsReload: true,
  pluginsUninstall: true,
  pluginsTrust: true,
  pluginsManage: true,
  healthView: true,
  observabilityView: true,
  settingsView: true,
  settingsManage: true,
  hostRestart: true
};

/** 写入已登录会话；默认全部能力可用、不处于强制改密或管理面阻断状态。 */
export function signIn(capabilities: Partial<Capabilities> = {}, mustChangePassword = false, managingBlocked = false): Account {
  const account: Account = {
    user: {
      id: '1',
      username: 'furion',
      displayName: 'Furion Admin',
      email: 'admin@example.com',
      roles: ['admin']
    },
    tenantId: 'default',
    sandboxVersion: '6.0.0',
    permissions: [],
    capabilities: { ...ALL_CAPABILITIES, ...capabilities },
    mustChangePassword,
    managingBlocked
  };
  useSession.getState().setAuthenticated(account);
  return account;
}

/** 给受保护请求一个本地访问令牌，避免客户端把它当成匿名会话。 */
export function applyTestTokens(): void {
  applyTokens(
    {
      accessToken: 'access-token',
      refreshToken: 'refresh-token',
      accessTokenExpiresAtUtc: new Date(Date.now() + 3_600_000).toISOString()
    },
    'furion-identity'
  );
}

/** 用例之间复位会话与令牌。 */
export function resetConsoleSession(): void {
  useSession.setState({ status: 'booting', account: null });
  clearSession();
}

/** 统一的中英文 provider + 独立 SWR 缓存；isolated=false 时使用默认全局缓存。 */
export function renderWithIntl(ui: ReactNode, locale: 'zh-CN' | 'en' = 'zh-CN', options: { isolated?: boolean } = {}): RenderResult {
  const content = (
    <NextIntlClientProvider locale={locale} messages={locale === 'zh-CN' ? zhCN : en}>
      <LayerProvider>{ui}</LayerProvider>
    </NextIntlClientProvider>
  );
  return render(options.isolated === false ? content : (
    <SWRConfig value={{ provider: () => new Map(), dedupingInterval: 0 }}>
      {content}
    </SWRConfig>
  ));
}
