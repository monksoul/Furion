'use client';

import { useEffect, useMemo, useRef, useState, type ReactNode } from 'react';
import { useTranslations } from 'next-intl';
import { AppWindow, ArrowRight, Eye, LayoutGrid, List, Pin, PinOff, Plus, Search, Settings2 } from 'lucide-react';
import { Button } from '@astryxdesign/core/Button';
import { Card } from '@astryxdesign/core/Card';
import { ClickableCard } from '@astryxdesign/core/ClickableCard';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Grid } from '@astryxdesign/core/Grid';
import { HStack } from '@astryxdesign/core/HStack';
import { Heading } from '@astryxdesign/core/Heading';
import { Icon } from '@astryxdesign/core/Icon';
import { IconButton } from '@astryxdesign/core/IconButton';
import { Section } from '@astryxdesign/core/Section';
import { Skeleton } from '@astryxdesign/core/Skeleton';
import { StackItem } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { ToggleButton, ToggleButtonGroup } from '@astryxdesign/core/ToggleButton';
import { VStack } from '@astryxdesign/core/VStack';
import { usePluginDetail } from '@/lib/api/hooks';
import { useQueryParams, setQueryValue } from '@/lib/query';
import { menuLabel } from '@/hooks/use-app-settings';
import type { PluginApp } from '@/lib/apps';
import { PageLayout } from '@/components/common/PageLayout';
import { PageSection } from '@/components/common/PageSection';
import { StatusLabel } from '@/components/common/StatusLabel';
import { PluginIcon } from '@/components/plugins/PluginRowItem';
import { usePreferences } from '@/stores/preferences';
import { useAppWindows } from '@/stores/app-windows';

/** 应用总览属性 */
export interface AppsOverviewProps {
  /** 可用应用，按设置里的菜单顺序 */
  apps: readonly PluginApp[];
  /** 置顶且仍然存在的应用 */
  pinned: readonly PluginApp[];
  /** 菜单项别名 */
  aliases: Readonly<Record<string, string>>;
  /** 是否可安装插件 */
  canInstall: boolean;
  /** 是否可写入应用设置 */
  canManageSettings: boolean;
  /** 打开应用 */
  onOpenApp: (pluginId: string) => void;
  /** 打开应用对应插件详情 */
  onViewDetails: (pluginId: string) => void;
  /** 打开插件安装视图 */
  onInstall: () => void;
  /** 置顶或取消置顶一个应用 */
  onTogglePin: (pluginId: string) => void;
  /** 打开应用设置 */
  onOpenSettings: () => void;
  /** 总览上方的提示区 */
  notice?: ReactNode;
}

/** 置顶按钮属性 */
interface PinButtonProps {
  /** 显示名 */
  displayName: string;
  /** 是否已置顶 */
  isPinned: boolean;
  /** 置顶或取消置顶 */
  onTogglePin: () => void;
}

/** 卡片右上角的置顶按钮 */
function PinButton({ displayName, isPinned, onTogglePin }: PinButtonProps) {
  const t = useTranslations('apps');
  const label = isPinned ? t('unpinFor', { name: displayName }) : t('pinFor', { name: displayName });
  return (
    <IconButton
      label={label}
      tooltip={label}
      icon={<Icon icon={isPinned ? PinOff : Pin} size="sm" />}
      variant="ghost"
      size="sm"
      onClick={(event) => {
        event.stopPropagation();
        onTogglePin();
      }}
    />
  );
}

/** 应用简介属性 */
interface AppDescriptionProps {
  /** 插件应用 */
  app: PluginApp;
  /** 最多显示几行 */
  maxLines: number;
}

/** 应用简介，懒加载详情，加载中显示骨架，没有简介时显示占位文案 */
function AppDescription({ app, maxLines }: AppDescriptionProps) {
  const t = useTranslations('apps');
  const containerRef = useRef<HTMLDivElement>(null);
  const [visible, setVisible] = useState(false);
  const provided = app.description != null && app.description.length > 0 ? app.description : null;

  useEffect(() => {
    if (provided !== null || visible) return;
    const node = containerRef.current;
    if (node === null || typeof IntersectionObserver === 'undefined') {
      setVisible(true);
      return;
    }
    const observer = new IntersectionObserver((entries) => {
      if (entries.some((entry) => entry.isIntersecting)) {
        setVisible(true);
        observer.disconnect();
      }
    });
    observer.observe(node);
    return () => observer.disconnect();
  }, [provided, visible]);

  const detail = usePluginDetail(provided === null && visible ? app.pluginId : null);
  const description = provided ?? detail.data?.about.description ?? null;

  let content: React.ReactNode;
  if (description !== null) {
    content = (
      <Text type="supporting" color="secondary" maxLines={maxLines}>
        {description}
      </Text>
    );
  } else if (provided === null && (!visible || detail.isLoading)) {
    content = <Skeleton width="60%" height={14} />;
  } else {
    content = (
      <Text type="supporting" color="secondary" maxLines={maxLines}>
        {t('noDescription')}
      </Text>
    );
  }

  return <div ref={containerRef}>{content}</div>;
}

/** 应用入口卡片属性 */
interface AppEntryCardProps {
  /** 当前应用 */
  app: PluginApp;
  /** 显示名，有别名时是别名 */
  displayName: string;
  /** 是否已置顶 */
  isPinned: boolean;
  /** 打开应用 */
  onOpen: () => void;
  /** 查看插件详情 */
  onViewDetails: () => void;
  /** 置顶或取消置顶 */
  onTogglePin: () => void;
  /** 是否可写入应用设置 */
  canManageSettings: boolean;
}

/** 应用入口卡片 */
function AppEntryCard({
  app,
  displayName,
  isPinned,
  onOpen,
  onViewDetails,
  onTogglePin,
  canManageSettings,
}: AppEntryCardProps) {
  const t = useTranslations('apps');
  const pluginsT = useTranslations('plugins');
  return (
    <Card padding={4}>
      <VStack gap={4} height="100%" justify="between">
        <VStack gap={3}>
          <HStack gap={3} vAlign="start" width="100%">
            <PluginIcon iconUrl={app.iconUrl} size={40} />
            <StackItem size="fill">
              <VStack gap={0.5}>
                <Heading level={3} maxLines={1}>
                  {displayName}
                </Heading>
                <HStack gap={2} vAlign="center" wrap="wrap">
                  <StatusLabel label={pluginsT('enabled')} tone="success" />
                  <Text type="supporting" color="secondary">
                    {t('versionLabel', { version: app.version })}
                  </Text>
                </HStack>
              </VStack>
            </StackItem>
            {canManageSettings ? (
              <PinButton displayName={displayName} isPinned={isPinned} onTogglePin={onTogglePin} />
            ) : null}
          </HStack>
          <AppDescription app={app} maxLines={2} />
        </VStack>
        <VStack gap={2}>
          <Text type="supporting" color="secondary" maxLines={1}>
            {app.pluginId}
          </Text>
          <HStack gap={2} vAlign="center" justify="between" wrap="wrap" width="100%">
            <Button
              label={pluginsT('actions.viewDetail')}
              variant="ghost"
              size="sm"
              icon={<Icon icon={Eye} size="sm" />}
              onClick={onViewDetails}
            />
            <Button
              label={t('openApp')}
              aria-label={t('openAppFor', { name: displayName })}
              variant="secondary"
              size="sm"
              endContent={<Icon icon={ArrowRight} size="sm" />}
              onClick={onOpen}
            />
          </HStack>
        </VStack>
      </VStack>
    </Card>
  );
}

/** 简洁应用卡片属性 */
interface AppCompactCardProps {
  /** 当前应用 */
  app: PluginApp;
  /** 显示名，有别名时是别名 */
  displayName: string;
  /** 是否已置顶 */
  isPinned: boolean;
  /** 打开应用 */
  onOpen: () => void;
  /** 置顶或取消置顶 */
  onTogglePin: () => void;
  /** 是否可写入应用设置 */
  canManageSettings: boolean;
}

/** 简洁应用卡片 */
function AppCompactCard({ app, displayName, isPinned, onOpen, onTogglePin, canManageSettings }: AppCompactCardProps) {
  const t = useTranslations('apps');
  return (
    <ClickableCard label={t('openAppFor', { name: displayName })} onClick={onOpen} padding={3}>
      <HStack gap={3} vAlign="center" width="100%">
        <PluginIcon iconUrl={app.iconUrl} size={40} />
        <StackItem size="fill">
          <VStack gap={0.5}>
            <Heading level={3} maxLines={1}>
              {displayName}
            </Heading>
            <AppDescription app={app} maxLines={1} />
          </VStack>
        </StackItem>
        {canManageSettings ? (
          <PinButton displayName={displayName} isPinned={isPinned} onTogglePin={onTogglePin} />
        ) : null}
      </HStack>
    </ClickableCard>
  );
}

/** 桌面图标属性 */
interface DesktopAppIconProps {
  /** 当前应用 */
  app: PluginApp;
  /** 显示名，有别名时是别名 */
  displayName: string;
  /** 打开应用 */
  onOpen: () => void;
}

/** 视窗模式下的桌面应用图标 */
function DesktopAppIcon({ app, displayName, onOpen }: DesktopAppIconProps) {
  const t = useTranslations('apps');
  return (
    <ClickableCard
      label={t('openAppFor', { name: displayName })}
      onClick={onOpen}
      padding={3}
      variant="transparent"
      width={112}
    >
      <VStack gap={2} width="100%">
        <HStack justify="center" width="100%">
          <PluginIcon iconUrl={app.iconUrl} size={48} />
        </HStack>
        <Text type="label" maxLines={1} justify="center">
          {displayName}
        </Text>
      </VStack>
    </ClickableCard>
  );
}

/** 按显示名、插件标识或版本筛选应用 */
function filterApps(apps: readonly PluginApp[], query: string, aliases: Readonly<Record<string, string>>): PluginApp[] {
  const keyword = query.trim().toLocaleLowerCase();
  if (keyword.length === 0) return [...apps];
  return apps.filter((app) =>
    [aliases[app.pluginId] ?? app.name, app.name, app.pluginId, app.version].some((value) =>
      value.toLocaleLowerCase().includes(keyword),
    ),
  );
}

/** 应用总览 */
export function AppsOverview({
  apps,
  pinned,
  aliases,
  canInstall,
  canManageSettings,
  onOpenApp,
  onViewDetails,
  onInstall,
  onTogglePin,
  onOpenSettings,
  notice,
}: AppsOverviewProps) {
  const t = useTranslations('apps');
  const [query, setQuery] = useState('');
  const params = useQueryParams();
  const appsView = usePreferences((state) => state.appsView);
  const setAppsView = usePreferences((state) => state.setAppsView);
  const windowMode = usePreferences((state) => state.windowMode);
  const setWindowMode = usePreferences((state) => state.setWindowMode);
  const autoCollapsedRail = useRef(false);

  const handleWindowModeChange = (enabled: boolean): void => {
    const prefs = usePreferences.getState();
    if (enabled) {
      if (!prefs.railCollapsed) {
        prefs.setRailCollapsed(true);
        autoCollapsedRail.current = true;
      } else {
        autoCollapsedRail.current = false;
      }
      const currentId = params.get('app');
      const current = currentId === null ? undefined : apps.find((item) => item.pluginId === currentId);
      if (current !== undefined) {
        useAppWindows.getState().openApp(current);
        setQueryValue('app', null, 'replace');
      }
    } else {
      if (autoCollapsedRail.current) {
        prefs.setRailCollapsed(false);
        autoCollapsedRail.current = false;
      }
      useAppWindows.getState().closeAll();
    }
    setWindowMode(enabled);
  };
  const handleViewModeChange = (value: string | null): void => {
    if (value === null) return;
    if (value === 'window') {
      if (!windowMode) handleWindowModeChange(true);
      return;
    }
    if (value !== 'grid' && value !== 'compact') return;
    if (windowMode) handleWindowModeChange(false);
    setAppsView(value);
  };
  const pinnedIds = useMemo(() => new Set(pinned.map((app) => app.pluginId)), [pinned]);
  const restApps = useMemo(() => apps.filter((app) => !pinnedIds.has(app.pluginId)), [apps, pinnedIds]);
  const isCompact = appsView === 'compact';
  const isSearching = query.trim().length > 0;
  const visibleApps = useMemo(
    () => filterApps(isSearching ? apps : restApps, query, aliases),
    [aliases, apps, isSearching, query, restApps],
  );
  const desktopApps = useMemo(
    () => filterApps([...pinned, ...restApps], query, aliases),
    [pinned, restApps, query, aliases],
  );
  const viewModeValue = windowMode ? 'window' : appsView;

  const renderCards = (items: readonly PluginApp[]): React.ReactNode => {
    if (isCompact) {
      return (
        <Grid columns={{ minWidth: 280, max: 4, repeat: 'fill' }} gap={2} align="stretch">
          {items.map((app) => (
            <AppCompactCard
              key={app.pluginId}
              app={app}
              displayName={menuLabel(app, aliases)}
              isPinned={pinnedIds.has(app.pluginId)}
              onOpen={() => onOpenApp(app.pluginId)}
              onTogglePin={() => onTogglePin(app.pluginId)}
              canManageSettings={canManageSettings}
            />
          ))}
        </Grid>
      );
    }

    return (
      <Grid columns={{ minWidth: 320, max: 3, repeat: 'fill' }} gap={3} align="stretch">
        {items.map((app) => (
          <AppEntryCard
            key={app.pluginId}
            app={app}
            displayName={menuLabel(app, aliases)}
            isPinned={pinnedIds.has(app.pluginId)}
            onOpen={() => onOpenApp(app.pluginId)}
            onViewDetails={() => onViewDetails(app.pluginId)}
            onTogglePin={() => onTogglePin(app.pluginId)}
            canManageSettings={canManageSettings}
          />
        ))}
      </Grid>
    );
  };

  return (
    <PageLayout
      title={t('homeTitle')}
      description={t('homeDescription')}
      isContentScrollable
      actions={
        apps.length > 0 ? (
          <HStack gap={2} vAlign="center" wrap="wrap">
            {canInstall ? (
              <Button
                label={t('installTitle')}
                variant="primary"
                icon={<Icon icon={Plus} size="sm" />}
                onClick={onInstall}
              />
            ) : null}
            {canManageSettings ? (
              <IconButton
                label={t('openSettings')}
                tooltip={t('openSettings')}
                icon={<Icon icon={Settings2} size="sm" />}
                variant="secondary"
                size="sm"
                onClick={onOpenSettings}
              />
            ) : null}
          </HStack>
        ) : undefined
      }
      headerExtra={
        apps.length > 0 ? (
          <HStack gap={3} vAlign="center" justify="between" wrap="wrap" width="100%">
            <TextInput
              type="search"
              label={t('searchLabel')}
              isLabelHidden
              placeholder={t('searchPlaceholder')}
              value={query}
              onChange={setQuery}
              hasClear
              startIcon={<Icon icon={Search} size="sm" color="secondary" />}
              width={280}
            />
            <ToggleButtonGroup label={t('viewModeLabel')} value={viewModeValue} onChange={handleViewModeChange}>
              <ToggleButton
                value="window"
                label={t('windowMode')}
                tooltip={t('windowMode')}
                icon={<Icon icon={AppWindow} size="sm" />}
                isIconOnly
              />
              <ToggleButton
                value="grid"
                label={t('viewModeGrid')}
                tooltip={t('viewModeGrid')}
                icon={<Icon icon={LayoutGrid} size="sm" />}
                isIconOnly
              />
              <ToggleButton
                value="compact"
                label={t('viewModeCompact')}
                tooltip={t('viewModeCompact')}
                icon={<Icon icon={List} size="sm" />}
                isIconOnly
              />
            </ToggleButtonGroup>
          </HStack>
        ) : undefined
      }
    >
      {notice !== undefined ? (
        <Section variant="transparent" padding={4}>
          {notice}
        </Section>
      ) : null}
      {windowMode ? (
        <Section variant="transparent" padding={4}>
          {apps.length === 0 ? (
            <EmptyState
              title={t('noAppsTitle')}
              description={t('noAppsDescription')}
              icon={<Icon icon={AppWindow} size="lg" color="secondary" />}
              actions={
                canInstall ? <Button label={t('installTitle')} variant="primary" onClick={onInstall} /> : undefined
              }
              isCompact
            />
          ) : desktopApps.length === 0 ? (
            <EmptyState
              title={t('noSearchResultsTitle')}
              description={t('noSearchResultsDescription')}
              icon={<Icon icon={Search} size="lg" color="secondary" />}
              actions={<Button label={t('clearSearch')} variant="secondary" onClick={() => setQuery('')} />}
              isCompact
            />
          ) : (
            <Grid columns={{ minWidth: 112, max: 20 }} gap={3} align="start" justify="start">
              {desktopApps.map((app) => (
                <DesktopAppIcon
                  key={app.pluginId}
                  app={app}
                  displayName={menuLabel(app, aliases)}
                  onOpen={() => onOpenApp(app.pluginId)}
                />
              ))}
            </Grid>
          )}
        </Section>
      ) : (
        <>
          {!isSearching && pinned.length > 0 ? (
            <PageSection title={t('pinnedTitle')} description={t('pinnedDescription')} count={pinned.length}>
              {renderCards(pinned)}
            </PageSection>
          ) : null}

          <PageSection
            title={isSearching ? t('searchResultsTitle') : t('entriesTitle')}
            description={isSearching ? t('searchResultsDescription', { query: query.trim() }) : t('entriesDescription')}
            count={visibleApps.length}
            action={
              isSearching ? (
                <Button label={t('clearSearch')} variant="ghost" size="sm" onClick={() => setQuery('')} />
              ) : undefined
            }
          >
            {apps.length === 0 ? (
              <EmptyState
                title={t('noAppsTitle')}
                description={t('noAppsDescription')}
                icon={<Icon icon={AppWindow} size="lg" color="secondary" />}
                actions={
                  canInstall ? <Button label={t('installTitle')} variant="primary" onClick={onInstall} /> : undefined
                }
                isCompact
              />
            ) : restApps.length === 0 && !isSearching ? (
              <EmptyState
                title={t('allPinnedTitle')}
                description={t('allPinnedDescription')}
                icon={<Icon icon={Pin} size="lg" color="secondary" />}
                isCompact
              />
            ) : visibleApps.length === 0 ? (
              <EmptyState
                title={t('noSearchResultsTitle')}
                description={t('noSearchResultsDescription')}
                icon={<Icon icon={Search} size="lg" color="secondary" />}
                actions={<Button label={t('clearSearch')} variant="secondary" onClick={() => setQuery('')} />}
                isCompact
              />
            ) : (
              renderCards(visibleApps)
            )}
          </PageSection>
        </>
      )}
    </PageLayout>
  );
}
