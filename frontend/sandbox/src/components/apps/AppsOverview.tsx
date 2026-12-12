'use client';

import { useTranslations } from 'next-intl';
import { AppWindow } from 'lucide-react';
import { Button } from '@astryxdesign/core/Button';
import { Card } from '@astryxdesign/core/Card';
import { ClickableCard } from '@astryxdesign/core/ClickableCard';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Grid } from '@astryxdesign/core/Grid';
import { HStack } from '@astryxdesign/core/HStack';
import { Heading } from '@astryxdesign/core/Heading';
import { Icon } from '@astryxdesign/core/Icon';
import { Skeleton } from '@astryxdesign/core/Skeleton';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { usePluginDetail } from '@/lib/api/hooks';
import type { PluginApp } from '@/lib/apps';
import { PageLayout } from '@/components/common/PageLayout';
import { PageSection } from '@/components/common/PageSection';
import { StatusLabel } from '@/components/common/StatusLabel';
import { PluginIcon } from '@/components/plugins/PluginRowItem';

/** 应用总览属性 */
export interface AppsOverviewProps {
  /** 可用应用 */
  apps: readonly PluginApp[];
  /** 是否可安装插件 */
  canInstall: boolean;
  /** 打开应用 */
  onOpenApp: (pluginId: string) => void;
  /** 打开应用对应插件详情 */
  onViewDetails: (pluginId: string) => void;
  /** 打开插件安装视图 */
  onInstall: () => void;
  /** 插件安装视图地址 */
  installHref: string;
}

/** 应用入口卡片属性 */
interface AppEntryCardProps {
  /** 当前应用 */
  app: PluginApp;
  /** 打开应用 */
  onOpen: () => void;
  /** 查看插件详情 */
  onViewDetails: () => void;
}

/** 安装插件卡片属性 */
interface InstallAppCardProps {
  /** 插件安装视图地址 */
  href: string;
}

/** 安装插件卡片 */
function InstallAppCard({ href }: InstallAppCardProps) {
  const t = useTranslations('apps');
  return (
    <ClickableCard label={t('installTitle')} href={href} variant="muted" padding={4}>
      <VStack width="100%" height="100%" gap={2} justify="center" align="center">
        <Text type="display-1" color="primary">
          {t('installGlyph')}
        </Text>
        <Text type="label" color="primary">
          {t('installTitle')}
        </Text>
      </VStack>
    </ClickableCard>
  );
}

/** 应用入口卡片 */
function AppEntryCard({ app, onOpen, onViewDetails }: AppEntryCardProps) {
  const t = useTranslations('apps');
  const pluginsT = useTranslations('plugins');
  const detail = usePluginDetail(app.pluginId);
  const description = detail.data?.about.description ?? null;
  return (
    <Card padding={4}>
      <VStack gap={3}>
        <HStack gap={3} vAlign="center">
          <PluginIcon iconUrl={app.iconUrl} size={40} />
          <VStack gap={0.5}>
            <HStack gap={2} vAlign="center" wrap="wrap">
              <Heading level={3}>{app.name}</Heading>
              <StatusLabel label={pluginsT('enabled')} tone="success" />
            </HStack>
            <Text type="supporting" color="secondary" maxLines={1}>
              {app.pluginId}
            </Text>
          </VStack>
        </HStack>
        {description !== null ? (
          <Text type="body" color="secondary" maxLines={1}>
            {description}
          </Text>
        ) : detail.isLoading ? (
          <Skeleton width="80%" height={16} />
        ) : (
          <Text type="supporting" color="secondary">
            {t('noDescription')}
          </Text>
        )}
        <HStack gap={3} vAlign="center" justify="between" wrap="wrap">
          <Text type="supporting" color="secondary">
            {t('versionLabel', { version: app.version })}
          </Text>
          <HStack gap={2} vAlign="center" wrap="wrap">
            <Button label={pluginsT('actions.viewDetail')} variant="ghost" size="sm" onClick={onViewDetails} />
            <Button label={t('openApp')} variant="secondary" size="sm" onClick={onOpen} />
          </HStack>
        </HStack>
      </VStack>
    </Card>
  );
}

/** 应用总览 */
export function AppsOverview({
  apps,
  canInstall,
  onOpenApp,
  onViewDetails,
  onInstall,
  installHref,
}: AppsOverviewProps) {
  const t = useTranslations('apps');

  return (
    <PageLayout title={t('homeTitle')} description={t('homeDescription')} isContentScrollable>
      <PageSection title={t('entriesTitle')} description={t('entriesDescription')} count={apps.length}>
        {apps.length === 0 ? (
          <EmptyState
            title={t('noAppsTitle')}
            description={t('noAppsDescription')}
            icon={<Icon icon={AppWindow} size="lg" color="secondary" />}
            actions={
              canInstall ? <Button label={t('installTitle')} variant="secondary" onClick={onInstall} /> : undefined
            }
            isCompact
          />
        ) : (
          <Grid columns={{ minWidth: 320, max: 3, repeat: 'fill' }} gap={4}>
            {canInstall ? <InstallAppCard href={installHref} /> : null}
            {apps.map((app) => (
              <AppEntryCard
                key={app.pluginId}
                app={app}
                onOpen={() => onOpenApp(app.pluginId)}
                onViewDetails={() => onViewDetails(app.pluginId)}
              />
            ))}
          </Grid>
        )}
      </PageSection>
    </PageLayout>
  );
}
