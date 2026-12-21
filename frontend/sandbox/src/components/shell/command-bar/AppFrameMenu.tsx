'use client';

import type { AppLocale } from '@/lib/constants';
import { refreshAppFrame } from '@/lib/apps';
import { usePluginApps } from '@/hooks/use-plugin-apps';
import { AppActionsMenu } from '@/components/apps/AppActionsMenu';

/** 应用 iframe 更多操作菜单属性 */
export interface AppFrameMenuProps {
  /** 当前语言 */
  locale: AppLocale;
  /** 当前 iframe 打开的插件标识 */
  pluginId: string;
}

/** 应用 iframe 更多操作菜单 */
export function AppFrameMenu({ locale, pluginId }: AppFrameMenuProps) {
  const { apps } = usePluginApps(true);
  const app = apps.find((item) => item.pluginId === pluginId);
  const displayName = app?.name ?? pluginId;
  const appUrl = app?.url ?? null;

  return (
    <AppActionsMenu
      locale={locale}
      pluginId={pluginId}
      displayName={displayName}
      appUrl={appUrl}
      onRefresh={refreshAppFrame}
    />
  );
}
