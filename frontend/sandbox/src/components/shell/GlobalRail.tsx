'use client';

import { useTranslations } from 'next-intl';
import {
  Activity,
  Blocks,
  Info,
  LayoutDashboard,
  ServerCog,
  UserRound
} from 'lucide-react';
import { SideNav, SideNavCollapseButton, SideNavItem, SideNavSection } from '@astryxdesign/core/SideNav';
import { Icon } from '@astryxdesign/core/Icon';
import { HStack } from '@astryxdesign/core/HStack';
import { StatusLabel } from '@/components/common/StatusLabel';
import { consoleHref } from '@/lib/api/base';
import { useAdminBase } from '@/lib/location';
import type { AppLocale } from '@/lib/constants';
import { useHostHealth } from '@/lib/api/hooks';
import { useDesktop } from '@/lib/media';
import { useSession } from '@/stores/session';
import { usePreferences } from '@/stores/preferences';
import { useSelectedWorkspace } from '@/hooks/use-workspace';
import { useHealthLabel } from '@/hooks/use-health-label';
import { healthDotTone } from '@/lib/status-tone';
import { railWidth } from '@/components/shell/rail.stylex';

/** 一级导航属性。 */
interface GlobalRailProps {
  /** 当前语言。 */
  locale: AppLocale;
}

/**
 * 一级工作区导航
 *
 * 六个工作域按「工作区 / 系统」分组，条目按能力显示。待处理入口在顶栏计数按钮，
 * 快捷键帮助在账户菜单，两者都不占用导航。折叠宽度 72px、展开 200px，
 * 折叠状态由偏好存储持久化；窄屏交给 AppShell 的抽屉渲染。
 *
 * @param props.locale 当前语言
 */
export function GlobalRail({ locale }: GlobalRailProps) {
  const t = useTranslations('rail');
  const healthLabel = useHealthLabel();
  const base = useAdminBase(locale);
  const desktop = useDesktop();
  const selected = useSelectedWorkspace(locale);
  const account = useSession((state) => state.account);
  const collapsed = usePreferences((state) => state.railCollapsed);
  const setCollapsed = usePreferences((state) => state.setRailCollapsed);
  const can = (capability: 'pluginsView' | 'settingsView' | 'hostRestart' | 'observabilityView' | 'healthView') => account?.capabilities[capability] === true;
  const canHealth = can('healthView');
  const health = useHostHealth(canHealth);

  const navHref = (path: string): string => consoleHref(base, locale, path);
  const collapseLabel = collapsed ? t('expand') : t('collapse');

  const healthStatus = health.data?.status ?? 'unknown';

  return (
    <SideNav
      aria-label={t('navigation')}
      xstyle={desktop ? (collapsed ? railWidth.collapsed : railWidth.expanded) : undefined}
      collapsible={{ hasButton: false, isCollapsed: collapsed, onCollapsedChange: setCollapsed }}
      footerIcons={
        <HStack gap={1} vAlign="center" justify={collapsed ? 'center' : 'between'} width="100%">
          <SideNavCollapseButton label={collapseLabel} />
          {!collapsed && canHealth ? (
            <StatusLabel label={healthLabel(healthStatus)} tone={healthDotTone(healthStatus)} />
          ) : null}
        </HStack>
      }
    >
      <SideNavSection title={t('workspace')}>
        <SideNavItem
          label={t('overview')}
          icon={<Icon icon={LayoutDashboard} size="sm" />}
          isSelected={selected === 'overview'}
          href={navHref('overview')}
        />
        {can('pluginsView') ? (
          <SideNavItem
            label={t('plugins')}
            icon={<Icon icon={Blocks} size="sm" />}
            isSelected={selected === 'plugins'}
            href={navHref('plugins')}
          />
        ) : null}
        {can('settingsView') || can('hostRestart') ? (
          <SideNavItem
            label={t('runtime')}
            icon={<Icon icon={ServerCog} size="sm" />}
            isSelected={selected === 'runtime'}
            href={navHref('runtime')}
          />
        ) : null}
        {can('observabilityView') ? (
          <SideNavItem
            label={t('observe')}
            icon={<Icon icon={Activity} size="sm" />}
            isSelected={selected === 'observe'}
            href={navHref('observe')}
          />
        ) : null}
      </SideNavSection>
      <SideNavSection title={t('system')}>

        <SideNavItem
          label={t('account')}
          icon={<Icon icon={UserRound} size="sm" />}
          isSelected={selected === 'account'}
          href={navHref('account')}
        />
        <SideNavItem
          label={t('about')}
          icon={<Icon icon={Info} size="sm" />}
          isSelected={selected === 'about'}
          href={navHref('about')}
        />
      </SideNavSection>
    </SideNav>
  );
}
