import type { ReactNode } from 'react';
import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { NextIntlClientProvider } from 'next-intl';
import { SWRConfig } from 'swr';
import { LayerProvider } from '@astryxdesign/core/Layer';
import { afterEach, beforeEach, describe, expect, it } from 'vitest';
import zhCN from '../../messages/zh-CN.json';
import { AccountView } from '@/components/account/AccountView';
import { SANDBOX_PERMISSIONS } from '@/lib/authz';
import { useSession } from '@/stores/session';
import { resetConsoleSession, signIn } from '../support/render';

/** 本次改版新增的账户文案；用例自带文案，不依赖消息文件的合入时点。 */
const EXTRA_ACCOUNT = {
  groupPlugins: '插件',
  groupHealth: '健康',
  groupObservability: '观测',
  groupSettings: '配置',
  groupHost: '宿主',
  permissionSource: '权限码来自访问令牌的 furion:permission 声明；以下能力由权限码派生，最终由服务端裁决。'
} as const;

/** 能力分组与 14 项标签的期望顺序。 */
const EXPECTED_GROUPS: ReadonlyArray<{ name: string; labels: readonly string[] }> = [
  {
    name: EXTRA_ACCOUNT.groupPlugins,
    labels: [
      zhCN.account.cap_pluginsView,
      zhCN.account.cap_pluginsInstall,
      zhCN.account.cap_pluginsUpgrade,
      zhCN.account.cap_pluginsEnable,
      zhCN.account.cap_pluginsDisable,
      zhCN.account.cap_pluginsReload,
      zhCN.account.cap_pluginsUninstall,
      zhCN.account.cap_pluginsTrust,
      zhCN.account.cap_pluginsManage
    ]
  },
  { name: EXTRA_ACCOUNT.groupHealth, labels: [zhCN.account.cap_healthView] },
  { name: EXTRA_ACCOUNT.groupObservability, labels: [zhCN.account.cap_observabilityView] },
  { name: EXTRA_ACCOUNT.groupSettings, labels: [zhCN.account.cap_settingsView, zhCN.account.cap_settingsManage] },
  { name: EXTRA_ACCOUNT.groupHost, labels: [zhCN.account.cap_hostRestart] }
];

/** 用中英文案、独立 SWR 缓存与 Astryx 层级容器渲染账户页。 */
function renderAccount(ui: ReactNode) {
  return render(
    <NextIntlClientProvider locale="zh-CN" messages={{ ...zhCN, account: { ...zhCN.account, ...EXTRA_ACCOUNT } }}>
      <SWRConfig value={{ provider: () => new Map(), dedupingInterval: 0 }}>
        <LayerProvider>{ui}</LayerProvider>
      </SWRConfig>
    </NextIntlClientProvider>
  );
}

describe('账户能力清单', () => {
  beforeEach(() => {
    signIn();
  });

  afterEach(() => {
    resetConsoleSession();
  });

  it('14 项能力按五个分组呈现，标签走账户文案并说明权限来源', async () => {
    renderAccount(<AccountView locale="zh-CN" />);
    await userEvent.click(screen.getByRole('button', { name: new RegExp(zhCN.account.permissionsDetails) }));

    const groupHeadings = screen
      .getAllByRole('heading', { level: 4 })
      .map((heading) => heading.textContent);
    expect(groupHeadings).toEqual(EXPECTED_GROUPS.map((group) => group.name));

    for (const group of EXPECTED_GROUPS) {
      const list = screen.getByRole('list', { name: group.name });
      expect(within(list).getAllByRole('listitem')).toHaveLength(group.labels.length);
      for (const label of group.labels) {
        expect(within(list).getByText(label)).toBeInTheDocument();
      }
    }

    expect(screen.getByText(EXTRA_ACCOUNT.permissionSource)).toBeInTheDocument();
  });

  it('每项能力按派生结果显示已授予或未授予', async () => {
    signIn({ pluginsInstall: false, settingsManage: false });
    renderAccount(<AccountView locale="zh-CN" />);
    await userEvent.click(screen.getByRole('button', { name: new RegExp(zhCN.account.permissionsDetails) }));

    const pluginList = screen.getByRole('list', { name: EXTRA_ACCOUNT.groupPlugins });
    const installLabel = within(pluginList).getByText(zhCN.account.cap_pluginsInstall);
    const installRow = installLabel.closest('li');
    expect(installRow).not.toBeNull();
    expect(within(installRow as HTMLElement).getByText(zhCN.account.capabilityDenied)).toBeInTheDocument();

    const viewRow = within(pluginList).getByText(zhCN.account.cap_pluginsView).closest('li');
    expect(viewRow).not.toBeNull();
    expect(within(viewRow as HTMLElement).getByText(zhCN.account.capabilityGranted)).toBeInTheDocument();

    const settingsList = screen.getByRole('list', { name: EXTRA_ACCOUNT.groupSettings });
    const manageRow = within(settingsList).getByText(zhCN.account.cap_settingsManage).closest('li');
    expect(manageRow).not.toBeNull();
    expect(within(manageRow as HTMLElement).getByText(zhCN.account.capabilityDenied)).toBeInTheDocument();
  });

  it('原始令牌权限码默认折叠，展开后显示权限码与通配说明', async () => {
    const account = signIn();
    useSession.getState().setAuthenticated({
      ...account,
      permissions: [SANDBOX_PERMISSIONS.pluginsInstall, SANDBOX_PERMISSIONS.hostRestart, '*']
    });
    renderAccount(<AccountView locale="zh-CN" />);
    await userEvent.click(screen.getByRole('button', { name: new RegExp(zhCN.account.permissionsDetails) }));
    const trigger = screen.getByRole('button', { name: new RegExp(zhCN.account.rawPermissions) });
    expect(trigger).toHaveAttribute('aria-expanded', 'false');

    await userEvent.click(trigger);
    expect(trigger).toHaveAttribute('aria-expanded', 'true');
    expect(screen.getByText(SANDBOX_PERMISSIONS.pluginsInstall)).toBeInTheDocument();
    expect(screen.getByText(SANDBOX_PERMISSIONS.hostRestart)).toBeInTheDocument();
    expect(screen.getByText(zhCN.account.wildcardPermissions)).toBeInTheDocument();
  });

  it('没有原始权限码时折叠区给出无权限说明', async () => {
    renderAccount(<AccountView locale="zh-CN" />);
    await userEvent.click(screen.getByRole('button', { name: new RegExp(zhCN.account.permissionsDetails) }));

    const trigger = screen.getByRole('button', { name: new RegExp(zhCN.account.rawPermissions) });
    await userEvent.click(trigger);
    expect(screen.getByText(zhCN.account.noPermissionsDescription)).toBeInTheDocument();
  });
});
