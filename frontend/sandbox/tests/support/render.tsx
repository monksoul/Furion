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

export const NOW_UTC = '2026-01-02T03:04:05Z';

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
  hostView: true,
  hostRestart: true,
  hostCollectGarbage: true,
  accessView: true,
  accessManage: true,
  auditsView: true,
};

export function signIn(
  capabilities: Partial<Capabilities> = {},
  managingBlocked = false,
  mustChangePassword = false,
): Account {
  const account: Account = {
    user: {
      id: '1',
      username: 'furion',
      displayName: 'Furion Admin',
      email: 'admin@example.com',
      roles: ['admin'],
    },
    tenantId: 'default',
    sandboxVersion: '6.0.0',
    permissions: [],
    mustChangePassword,
    capabilities: { ...ALL_CAPABILITIES, ...capabilities },
    managingBlocked,
  };
  useSession.getState().setAuthenticated(account);
  return account;
}

export function applyTestTokens(): void {
  applyTokens(
    {
      accessToken: 'access-token',
      refreshToken: 'refresh-token',
      accessTokenExpiresAtUtc: new Date(Date.now() + 3_600_000).toISOString(),
    },
    'furion-identity',
  );
}

export function resetConsoleSession(): void {
  useSession.setState({ status: 'booting', account: null });
  clearSession();
}

export function renderWithIntl(
  ui: ReactNode,
  locale: 'zh-CN' | 'en' = 'zh-CN',
  options: { isolated?: boolean } = {},
): RenderResult {
  const content = (
    <NextIntlClientProvider locale={locale} messages={locale === 'zh-CN' ? zhCN : en}>
      <LayerProvider>{ui}</LayerProvider>
    </NextIntlClientProvider>
  );
  return render(
    options.isolated === false ? (
      content
    ) : (
      <SWRConfig value={{ provider: () => new Map(), dedupingInterval: 0 }}>{content}</SWRConfig>
    ),
  );
}
