'use client';

import { useTranslations } from 'next-intl';
import { Bell, ListTodo, RefreshCw, Search } from 'lucide-react';
import { TopNav, TopNavHeading } from '@astryxdesign/core/TopNav';
import { Breadcrumbs, BreadcrumbItem } from '@astryxdesign/core/Breadcrumbs';
import { HStack } from '@astryxdesign/core/HStack';
import { Icon } from '@astryxdesign/core/Icon';
import { IconButton } from '@astryxdesign/core/IconButton';
import { consoleHref } from '@/lib/api/base';
import { useAdminBase } from '@/lib/location';
import type { AppLocale } from '@/lib/constants';
import { useAttention } from '@/hooks/use-attention';
import { useDesktop } from '@/lib/media';
import { BrandMark } from '@/components/common/BrandMark';
import { useSession } from '@/stores/session';
import { useUi } from '@/stores/ui';
import { useTasks, activeTaskCount } from '@/stores/tasks';
import { useConsoleContext } from '@/components/shell/use-console-context';
import { useFullRefresh } from '@/components/shell/use-full-refresh';
import { CountButton } from '@/components/shell/command-bar/CountButton';
import { ThemeMenu } from '@/components/shell/command-bar/ThemeMenu';
import { LanguageMenu } from '@/components/shell/command-bar/LanguageMenu';
import { UserMenu } from '@/components/shell/command-bar/UserMenu';
import { useWideLayout } from '@/components/shell/command-bar/use-wide-layout';

/** 顶栏属性。 */
interface CommandBarProps {
  /** 当前语言。 */
  locale: AppLocale;
}

/**
 * 顶栏
 *
 * 左侧是产品标识与当前位置（工作区，插件详情时追加插件名）；
 * 右侧依次是命令面板入口、全量刷新、主题、语言、待处理、任务与账户菜单。
 * 窄屏保留命令入口与当前标题，主题、语言与刷新收进账户菜单。
 *
 * @param props.locale 当前语言
 */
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
  const context = useConsoleContext(locale);
  const account = useSession((state) => state.account);
  const setPaletteOpen = useUi((state) => state.setPaletteOpen);
  const setShortcutsOpen = useUi((state) => state.setShortcutsOpen);
  const setAttentionOpen = useUi((state) => state.setAttentionOpen);
  const setTaskTrayOpen = useUi((state) => state.setTaskTrayOpen);
  const tasks = useTasks((state) => state.tasks);
  const { isRefreshing, refreshAll } = useFullRefresh();
  const attention = useAttention({
    plugins: account?.capabilities.pluginsView === true,
    health: account?.capabilities.healthView === true
  });

  const taskCount = activeTaskCount(tasks);
  const overviewHref = consoleHref(base, locale, 'overview');
  const displayName = account?.user.displayName ?? account?.user.username ?? t('userMenu');
  const contextLabel = context.detailTitle ?? context.workspaceLabel;

  return (
    <TopNav
      label={rail('navigation')}
      heading={
        <TopNavHeading
          heading={desktop ? app('name') : contextLabel.length > 0 ? contextLabel : app('brandShort')}
          logo={<BrandMark size={24} />}
          headingHref={overviewHref}
        />
      }
      startContent={desktop && context.workspace !== null ? (
        <Breadcrumbs variant="supporting" label={t('context')}>
          <BreadcrumbItem href={consoleHref(base, locale, context.workspace)}>{context.workspaceLabel}</BreadcrumbItem>
          {context.detailTitle !== null ? <BreadcrumbItem isCurrent>{context.detailTitle}</BreadcrumbItem> : null}
        </Breadcrumbs>
      ) : undefined}
      endContent={
        <HStack gap={2} vAlign="center">
          <IconButton
            label={t('search')}
            tooltip={t('search')}
            variant="ghost"
            size="sm"
            icon={<Icon icon={Search} size="sm" />}
            onClick={() => setPaletteOpen(true)}
          />
          {desktop ? (
            <IconButton
              label={common('refresh')}
              tooltip={common('refresh')}
              variant="ghost"
              size="sm"
              isLoading={isRefreshing}
              icon={<Icon icon={RefreshCw} size="sm" />}
              onClick={refreshAll}
            />
          ) : null}
          {wide ? <ThemeMenu /> : null}
          {wide ? <LanguageMenu locale={locale} /> : null}
          <CountButton label={attentionT('title')} icon={Bell} count={attention.count} onClick={() => setAttentionOpen(true)} />
          {desktop || taskCount > 0 ? (
            <CountButton label={taskT('title')} icon={ListTodo} count={taskCount} onClick={() => setTaskTrayOpen(true)} />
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
