'use client';

import { useTranslations } from 'next-intl';
import { Card } from '@astryxdesign/core/Card';
import { HStack } from '@astryxdesign/core/HStack';
import { VStack } from '@astryxdesign/core/VStack';
import { Button } from '@astryxdesign/core/Button';
import { Heading } from '@astryxdesign/core/Heading';
import { Skeleton } from '@astryxdesign/core/Skeleton';
import { Text } from '@astryxdesign/core/Text';
import { useBootstrap, useHostHealth } from '@/lib/api/hooks';
import { formatVersion } from '@/lib/format';
import { healthDotTone } from '@/lib/status-tone';
import { useHealthLabel } from '@/hooks/use-health-label';
import { useSession } from '@/stores/session';
import { AsyncSection } from '@/components/common/AsyncSection';
import { LoadingSection } from '@/components/common/LoadingSection';
import { StatusLabel } from '@/components/common/StatusLabel';
import { OverviewMetrics } from '@/components/overview/OverviewMetrics';

/** 系统状态区块属性。 */
export interface OverviewHeroProps {
  /** 当前语言。 */
  locale: string;
}

/**
 * 系统状态：宿主身份与插件规模
 *
 * 只呈现后端有证据的字段：宿主版本、管理前缀、宿主健康状态与插件数量。
 * 不展示运行时长、内存、CPU、环境名或启动耗时。
 */
export function OverviewHero({ locale }: OverviewHeroProps) {
  const t = useTranslations('overview');
  const common = useTranslations('common');
  const runtimeT = useTranslations('runtime');
  const healthLabel = useHealthLabel();
  const account = useSession((state) => state.account);
  const canHealth = account?.capabilities.healthView === true;
  const bootstrap = useBootstrap();
  const health = useHostHealth(canHealth);
  const version = formatVersion(bootstrap.data?.brainVersion);
  const prefix = bootstrap.data?.apiPrefix ?? '—';

  const healthNode = !canHealth ? (
    <Text type="supporting" color="secondary">{t('healthPermissionMissing')}</Text>
  ) : health.data !== undefined ? (
    <StatusLabel label={healthLabel(health.data.status)} tone={healthDotTone(health.data.status)} />
  ) : health.error !== undefined ? (
    <HStack gap={2} vAlign="center" wrap="wrap">
      <Text type="supporting" color="secondary">{t('pulseUnavailable')}</Text>
      <Button label={common('retry')} variant="ghost" size="sm" onClick={() => void health.mutate()} />
    </HStack>
  ) : (
    <Skeleton width={140} height={16} />
  );

  return (
    <Card variant="muted" padding={5}>
      <VStack gap={4}>
        <HStack gap={3} justify="between" vAlign="start" wrap="wrap">
          <VStack gap={1}>
            <Heading level={2}>{t('pulseTitle')}</Heading>
            <Text type="supporting" color="secondary">{t('pulseDescription')}</Text>
          </VStack>
          {healthNode}
        </HStack>
        <AsyncSection
          isLoading={bootstrap.isLoading}
          isValidating={bootstrap.isValidating}
          error={bootstrap.error}
          hasData={bootstrap.data !== undefined}
          onRetry={() => void bootstrap.mutate()}
          skeleton={<LoadingSection rows={1} compact />}
        >
          <HStack gap={6} wrap="wrap">
            <VStack gap={0.5}>
              <Text type="label">{runtimeT('brainVersion')}</Text>
              <Text type="code" maxLines={1}>{version}</Text>
            </VStack>
            <VStack gap={0.5}>
              <Text type="label">{t('routePrefix')}</Text>
              <Text type="code" maxLines={1}>{prefix}</Text>
            </VStack>
          </HStack>
        </AsyncSection>
        <OverviewMetrics locale={locale} />
      </VStack>
    </Card>
  );
}
