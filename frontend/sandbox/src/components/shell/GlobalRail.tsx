'use client';

import { useTranslations } from 'next-intl';
import {
  Activity,
  AppWindow,
  Blocks,
  Info,
  LayoutDashboard,
  LayoutGrid,
  ServerCog,
  ShieldCheck,
  UserRound,
} from 'lucide-react';
import { Badge } from '@astryxdesign/core/Badge';
import { SideNav, SideNavCollapseButton, SideNavItem, SideNavSection } from '@astryxdesign/core/SideNav';
import { Icon } from '@astryxdesign/core/Icon';
import { HStack } from '@astryxdesign/core/HStack';
import { StatusLabel } from '@/components/common/StatusLabel';
import { consoleHref } from '@/lib/api/base';
import { useAdminBase } from '@/lib/location';
import type { AppLocale } from '@/lib/constants';
import { useHostHealth } from '@/lib/api/hooks';
import { goToQueryUrl, useQueryParams } from '@/lib/query';
import { openApp as openAppWindow } from '@/lib/app-window';
import { useSession } from '@/stores/session';
import { usePreferences } from '@/stores/preferences';
import { usePluginApps } from '@/hooks/use-plugin-apps';
import { menuLabel, menuSections, useAppSettingsState } from '@/hooks/use-app-settings';
import { useAttention } from '@/hooks/use-attention';
import { useSelectedWorkspace } from '@/hooks/use-workspace';
import { useHealthLabel } from '@/hooks/use-health-label';
import { healthDotTone } from '@/lib/status-tone';
import type { Capability } from '@/lib/authz';
import { PluginIcon } from '@/components/plugins/PluginRowItem';

/** 一级导航属性 */
interface GlobalRailProps {
  /** 当前语言 */
  locale: AppLocale;
}

/** 一级工作区导航 */
export function GlobalRail({ locale }: GlobalRailProps) {
  const t = useTranslations('rail');
  const common = useTranslations('common');
  const healthLabel = useHealthLabel();
  const base = useAdminBase(locale);
  const selected = useSelectedWorkspace(locale);
  const params = useQueryParams();
  const account = useSession((state) => state.account);
  const collapsed = usePreferences((state) => state.railCollapsed);
  const setCollapsed = usePreferences((state) => state.setRailCollapsed);
  const windowMode = usePreferences((state) => state.windowMode);
  const can = (capability: Capability) => account?.capabilities[capability] === true;
  const canHealth = can('healthView');
  const health = useHostHealth(canHealth);
  const attention = useAttention({ plugins: can('pluginsView'), health: canHealth });
  const { apps, isLoading: appsLoading, isError: appsError } = usePluginApps(can('pluginsView'));
  const appSettings = useAppSettingsState(can('pluginsView'));
  const sections = menuSections(apps, appSettings.settings, t('plugins'));
  const selectedApp = selected === 'apps' ? params.get('app') : null;
  const appsMode = selected === 'apps' && can('pluginsView');

  const navHref = (path: string): string => consoleHref(base, locale, path);
  const collapseLabel = collapsed ? t('expand') : t('collapse');
  const pluginsHref = navHref('plugins');

  const healthStatus = health.data?.status ?? 'unknown';

  const appsItems = appsLoading ? (
    <SideNavItem label={t('appsLoading')} icon={<Icon icon={AppWindow} size="sm" />} isDisabled />
  ) : (
    <>
      {appsError ? (
        <SideNavItem label={t('appsUnavailable')} icon={<Icon icon={AppWindow} size="sm" />} isDisabled />
      ) : null}
      {(sections.length > 0 ? sections : [{ name: t('plugins'), apps: [] }]).map((section) => (
        <SideNavSection key={section.name} title={section.name}>
          {section.apps.map((app) => {
            const href = navHref('apps?app=' + encodeURIComponent(app.pluginId));
            return (
              <SideNavItem
                key={app.pluginId}
                label={menuLabel(app, appSettings.settings.aliases)}
                icon={<PluginIcon iconUrl={app.iconUrl} size={20} />}
                isSelected={selectedApp === app.pluginId}
                href={href}
                onClick={(event) => {
                  if (event.metaKey || event.ctrlKey || event.shiftKey || event.altKey || event.button !== 0) return;
                  event.preventDefault();
                  openAppWindow(app, () => goToQueryUrl(href));
                }}
              />
            );
          })}
        </SideNavSection>
      ))}
      {apps.length === 0 ? (
        <SideNavItem label={common('openPlugins')} icon={<Icon icon={LayoutGrid} size="sm" />} href={pluginsHref} />
      ) : null}
    </>
  );

  return (
    <SideNav
      aria-label={t('navigation')}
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
      {appsMode ? (
        <>
          <SideNavSection title={t('appsSection')}>
            <SideNavItem
              label={t('appsOverview')}
              icon={<Icon icon={LayoutDashboard} size="sm" />}
              isSelected={selectedApp === null}
              href={navHref('apps')}
              onClick={(event) => {
                if (event.metaKey || event.ctrlKey || event.shiftKey || event.altKey || event.button !== 0) return;
                event.preventDefault();
                goToQueryUrl(navHref('apps'));
              }}
            />
          </SideNavSection>
          {windowMode ? null : appsItems}
        </>
      ) : (
        <>
          <SideNavSection title={t('workspace')}>
            <SideNavItem
              label={t('overview')}
              icon={<Icon icon={LayoutDashboard} size="sm" />}
              isSelected={selected === 'overview'}
              href={navHref('overview')}
              endContent={
                attention.count > 0 ? (
                  <Badge variant="warning" label={attention.count > 99 ? '99+' : String(attention.count)} />
                ) : undefined
              }
            />
            {can('pluginsView') ? (
              <SideNavItem
                label={t('plugins')}
                icon={<Icon icon={Blocks} size="sm" />}
                isSelected={selected === 'plugins'}
                href={navHref('plugins')}
              />
            ) : null}
            {can('settingsView') || can('hostRestart') || can('hostView') ? (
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
            {can('accessView') || can('auditsView') ? (
              <SideNavItem
                label={t('access')}
                icon={<Icon icon={ShieldCheck} size="sm" />}
                isSelected={selected === 'access'}
                href={navHref(can('accessView') ? 'access' : 'access?view=audits')}
              />
            ) : null}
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
        </>
      )}
    </SideNav>
  );
}
