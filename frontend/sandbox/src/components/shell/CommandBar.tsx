'use client';

import { useTranslations } from 'next-intl';
import { Bell, ListTodo, RefreshCw, Search } from 'lucide-react';
import { TopNav, TopNavHeading, TopNavItem } from '@astryxdesign/core/TopNav';
import { Token } from '@astryxdesign/core/Token';
import { Button } from '@astryxdesign/core/Button';
import { Kbd } from '@astryxdesign/core/Kbd';
import { HStack } from '@astryxdesign/core/HStack';
import { Icon } from '@astryxdesign/core/Icon';
import { IconButton } from '@astryxdesign/core/IconButton';
import { consoleHref } from '@/lib/api/base';
import { useAdminBase } from '@/lib/location';
import type { AppLocale } from '@/lib/constants';
import { refreshAppFrame } from '@/lib/apps';
import { goToQueryUrl, useQueryParams } from '@/lib/query';
import { useSelectedWorkspace } from '@/hooks/use-workspace';
import { useAttention } from '@/hooks/use-attention';
import { useDesktop } from '@/lib/media';
import { BrandMark } from '@/components/common/BrandMark';
import { useSession } from '@/stores/session';
import { useUi } from '@/stores/ui';
import { usePreferences } from '@/stores/preferences';
import { useTasks, activeTaskCount } from '@/stores/tasks';
import { useFullRefresh } from '@/components/shell/use-full-refresh';
import { AppFrameMenu } from '@/components/shell/command-bar/AppFrameMenu';
import { CountButton } from '@/components/shell/command-bar/CountButton';
import { LanguageMenu } from '@/components/shell/command-bar/LanguageMenu';
import { ResourceMenu } from '@/components/shell/command-bar/ResourceMenu';
import { UserMenu } from '@/components/shell/command-bar/UserMenu';
import { useWideLayout } from '@/components/shell/command-bar/use-wide-layout';

/** 顶栏属性 */
interface CommandBarProps {
  /** 当前语言 */
  locale: AppLocale;
}

/** 控制台顶栏 */
export function CommandBar({ locale }: CommandBarProps) {
  const t = useTranslations('commandBar');
  const rail = useTranslations('rail');
  const app = useTranslations('app');
  const taskT = useTranslations('task');
  const attentionT = useTranslations('plugins.attention');
  const common = useTranslations('common');
  const desktop = useDesktop();
  const wide = useWideLayout();
  const base = useAdminBase(locale);
  const account = useSession((state) => state.account);
  const setPaletteOpen = useUi((state) => state.setPaletteOpen);
  const setShortcutsOpen = useUi((state) => state.setShortcutsOpen);
  const setAttentionOpen = useUi((state) => state.setAttentionOpen);
  const setTaskTrayOpen = useUi((state) => state.setTaskTrayOpen);
  const tasks = useTasks((state) => state.tasks);
  const windowMode = usePreferences((state) => state.windowMode);
  const { isRefreshing, refreshAll } = useFullRefresh();
  const selected = useSelectedWorkspace(locale);
  const params = useQueryParams();
  const canApps = account?.capabilities.pluginsView === true;
  const appsHref = consoleHref(base, locale, 'apps');
  const appId = params.get('app');
  const isAppFrame = selected === 'apps' && !windowMode && appId !== null;
  const appFramePluginId = isAppFrame ? appId : null;
  const refresh = (): void => {
    if (isAppFrame) {
      refreshAppFrame();
      return;
    }
    refreshAll();
  };
  const attention = useAttention({
    plugins: account?.capabilities.pluginsView === true,
    health: account?.capabilities.healthView === true,
  });

  const taskCount = activeTaskCount(tasks);
  const overviewHref = consoleHref(base, locale, 'overview');
  const managementHref = overviewHref;
  const displayName = account?.user.displayName ?? account?.user.username ?? t('userMenu');

  return (
    <TopNav
      label={rail('navigation')}
      heading={
        <TopNavHeading
          heading={desktop ? app('name') : app('brandShort')}
          logo={<BrandMark size={24} />}
          headingHref={canApps ? appsHref : overviewHref}
          headerEndContent={<Token size="sm" label={app('edition')} />}
        />
      }
      startContent={
        <HStack gap={1}>
          {canApps ? (
            <TopNavItem
              label={rail('apps')}
              href={appsHref}
              isSelected={selected === 'apps'}
              onClick={(event) => {
                if (event.metaKey || event.ctrlKey || event.shiftKey || event.altKey || event.button !== 0) return;
                event.preventDefault();
                goToQueryUrl(appsHref);
              }}
            />
          ) : null}
          <TopNavItem label={rail('management')} href={managementHref} isSelected={selected !== 'apps'} />
        </HStack>
      }
      endContent={
        <HStack gap={2} vAlign="center">
          {appFramePluginId !== null ? (
            <div data-app-frame-menu="">
              <AppFrameMenu locale={locale} pluginId={appFramePluginId} />
            </div>
          ) : null}
          {wide ? (
            <Button
              label={t('search')}
              variant="secondary"
              size="sm"
              icon={<Icon icon={Search} size="sm" />}
              endContent={
                <span aria-hidden="true">
                  <Kbd keys="mod+k" />
                </span>
              }
              onClick={() => setPaletteOpen(true)}
            />
          ) : (
            <IconButton
              label={t('search')}
              tooltip={t('search')}
              variant="ghost"
              size="sm"
              icon={<Icon icon={Search} size="sm" />}
              onClick={() => setPaletteOpen(true)}
            />
          )}
          {desktop ? (
            <IconButton
              label={common('refresh')}
              tooltip={common('refresh')}
              variant="ghost"
              size="sm"
              isLoading={isRefreshing}
              icon={<Icon icon={RefreshCw} size="sm" />}
              onClick={refresh}
            />
          ) : null}
          <ResourceMenu locale={locale} />
          {wide ? <LanguageMenu locale={locale} /> : null}
          <CountButton
            label={attentionT('title')}
            icon={Bell}
            count={attention.count}
            onClick={() => setAttentionOpen(true)}
          />
          {desktop || taskCount > 0 ? (
            <CountButton
              label={taskT('title')}
              icon={ListTodo}
              count={taskCount}
              onClick={() => setTaskTrayOpen(true)}
            />
          ) : null}
          <UserMenu
            locale={locale}
            displayName={displayName}
            isCompact={!wide}
            onOpenShortcuts={() => setShortcutsOpen(true)}
          />
        </HStack>
      }
    />
  );
}
