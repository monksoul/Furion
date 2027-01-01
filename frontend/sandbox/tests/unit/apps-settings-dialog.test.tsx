import type { ReactNode } from 'react';
import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { NextIntlClientProvider } from 'next-intl';
import { SWRConfig } from 'swr';
import { LayerProvider } from '@astryxdesign/core/Layer';
import { describe, expect, it } from 'vitest';
import zhCN from '../../messages/zh-CN.json';
import { AppsSettingsDialog } from '@/components/apps/AppsSettingsDialog';
import type { AppSettings } from '@/lib/api/schemas';
import type { PluginApp } from '@/lib/apps';

const APP: PluginApp = {
  pluginId: 'demo',
  name: 'Demo',
  version: '1.0.0',
  iconUrl: null,
  installedAtUtc: null,
  description: null,
  url: '/furion/demo/',
};

function shell(children: ReactNode): ReactNode {
  return (
    <NextIntlClientProvider locale="zh-CN" messages={zhCN}>
      <SWRConfig value={{ provider: () => new Map(), dedupingInterval: 0 }}>
        <LayerProvider>{children}</LayerProvider>
      </SWRConfig>
    </NextIntlClientProvider>
  );
}

function dialog(settings: AppSettings): ReactNode {
  return shell(
    <AppsSettingsDialog
      isOpen
      onOpenChange={() => {}}
      apps={[APP]}
      settings={settings}
      isSaving={false}
      error={null}
      onSave={async () => settings}
    />,
  );
}

describe('应用设置对话框草稿', () => {
  it('后台设置重新验证时不会覆盖正在编辑的草稿', async () => {
    const initial: AppSettings = {
      pinnedPluginIds: [],
      groups: [],
      ungroupedPluginIds: ['demo'],
      aliases: {},
    };
    const { rerender } = render(<>{dialog(initial)}</>);

    const aliasInput = await screen.findByLabelText(zhCN.apps.settings.aliasFor.replace('{name}', 'Demo'));
    await userEvent.type(aliasInput, '我的应用');
    expect(aliasInput).toHaveValue('我的应用');

    rerender(<>{dialog({ ...initial })}</>);
    expect(screen.getByLabelText(zhCN.apps.settings.aliasFor.replace('{name}', 'Demo'))).toHaveValue('我的应用');
  });

  it('未编辑草稿时跟随最新的后台设置', async () => {
    const initial: AppSettings = {
      pinnedPluginIds: [],
      groups: [],
      ungroupedPluginIds: ['demo'],
      aliases: {},
    };
    const { rerender } = render(<>{dialog(initial)}</>);

    await screen.findByLabelText(zhCN.apps.settings.aliasFor.replace('{name}', 'Demo'));
    rerender(<>{dialog({ ...initial, aliases: { demo: '后台别名' } })}</>);

    expect(await screen.findByDisplayValue('后台别名')).toBeInTheDocument();
  });
});
