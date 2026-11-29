'use client';

import { useTranslations } from 'next-intl';
import { ShieldCheck } from 'lucide-react';
import { Button } from '@astryxdesign/core/Button';
import { Card } from '@astryxdesign/core/Card';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { HStack } from '@astryxdesign/core/HStack';
import { Heading } from '@astryxdesign/core/Heading';
import { Icon } from '@astryxdesign/core/Icon';
import { List, ListItem } from '@astryxdesign/core/List';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { consoleHref } from '@/lib/api/base';
import { useHostHealth, usePluginHealthList } from '@/lib/api/hooks';
import { goToQueryUrl } from '@/lib/query';
import { useAdminBase } from '@/lib/location';
import { healthDotTone } from '@/lib/status-tone';
import { useHealthLabel } from '@/hooks/use-health-label';
import { ErrorState } from '@/components/common/ErrorState';
import { LoadingSection } from '@/components/common/LoadingSection';
import { StatusLabel } from '@/components/common/StatusLabel';
import { HealthChecks } from '@/components/common/health/HealthChecks';

/** 健康状况面板属性。 */
export interface HealthSnapshotProps {
  /** 当前语言。 */
  locale: string;
}

/**
 * 宿主检查项与健康异常的插件
 *
 * 两块数据独立加载、独立报错。每项健康检查给出状态文字与耗时，
 * 状态颜色始终与文字同时出现；健康异常与插件失败状态是两件事。
 */
export function HealthSnapshot({ locale }: HealthSnapshotProps) {
  const t = useTranslations('overview');
  const healthLabel = useHealthLabel();
  const health = useHostHealth();
  const pluginHealth = usePluginHealthList();
  const base = useAdminBase(locale);
  const failing = (pluginHealth.data?.items ?? []).filter((item) => item.status !== 'healthy');

  return (
    <Card padding={5}>
      <VStack gap={3}>
        <VStack gap={1}>
          <Heading level={2}>{t('healthTitle')}</Heading>
          <Text type="supporting" color="secondary">{t('healthDescription')}</Text>
          <Text type="supporting" color="secondary">{t('healthRealtimeNote')}</Text>
        </VStack>
        <HealthChecks
          variant="list"
          status={health.data?.status}
          checks={health.data?.checks ?? []}
          locale={locale}
          empty={<EmptyState title={t('noChecks')} icon={<Icon icon={ShieldCheck} size="lg" color="secondary" />} isCompact />}
          error={health.error}
          isLoading={health.isLoading}
          isValidating={health.isValidating}
          hasData={health.data !== undefined}
          onRetry={() => void health.mutate()}
          loadingRows={2}
        />
        <VStack gap={2}>
          <VStack gap={1}>
            <Heading level={3}>{t('unhealthyPlugins')}</Heading>
            <Text type="supporting" color="secondary">{t('unhealthyPluginsDescription')}</Text>
          </VStack>
          {pluginHealth.error !== undefined ? <ErrorState error={pluginHealth.error} onRetry={() => void pluginHealth.mutate()} compact /> : null}
          {pluginHealth.isLoading ? <LoadingSection rows={2} compact /> : null}
          {!pluginHealth.isLoading && pluginHealth.error === undefined && failing.length === 0 ? (
            <HStack gap={2} vAlign="center" wrap="wrap">
              <Icon icon={ShieldCheck} size="sm" color="success" />
              <Text type="body" weight="semibold">{t('noFailingPlugins')}</Text>
              <Text type="supporting" color="secondary">{t('noFailingPluginsDescription')}</Text>
            </HStack>
          ) : null}
          {failing.length > 0 ? (
            <List hasDividers density="compact">
              {failing.map((item) => (
                <ListItem
                  key={item.pluginId}
                  label={<Text type="code" maxLines={1}>{item.pluginId}</Text>}
                  description={<StatusLabel label={healthLabel(item.status)} tone={healthDotTone(item.status)} />}
                  endContent={
                    <Button
                      label={t('openHealthDetail')}
                      variant="ghost"
                      size="sm"
                      endContent={<Icon icon={ShieldCheck} size="sm" />}
                      onClick={() => goToQueryUrl(consoleHref(base, locale, 'plugins?view=detail&id=' + encodeURIComponent(item.pluginId)))}
                    />
                  }
                />
              ))}
            </List>
          ) : null}
          {failing.length > 0 ? (
            <HStack gap={2} vAlign="center">
              <Text type="supporting" color="secondary">{t('unhealthyPluginsScope')}</Text>
            </HStack>
          ) : null}
        </VStack>
      </VStack>
    </Card>
  );
}
