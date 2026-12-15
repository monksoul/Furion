'use client';

import { useTranslations } from 'next-intl';
import { HStack } from '@astryxdesign/core/HStack';
import { Button } from '@astryxdesign/core/Button';
import { Skeleton } from '@astryxdesign/core/Skeleton';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { useBootstrap, useHostHealth } from '@/lib/api/hooks';
import { formatVersion } from '@/lib/format';
import { healthDotTone } from '@/lib/status-tone';
import { useHealthLabel } from '@/hooks/use-health-label';
import { useSession } from '@/stores/session';
import { AsyncSection } from '@/components/common/AsyncSection';
import { LoadingSection } from '@/components/common/LoadingSection';
import { PageSection } from '@/components/common/PageSection';
import { StatusLabel } from '@/components/common/StatusLabel';
import { OverviewMetrics } from '@/components/overview/OverviewMetrics';

/** 系统状态区块属性 */
export interface OverviewHeroProps {
  /** 当前语言 */
  locale: string;
}

/** 系统状态区块 */
export function OverviewHero({ locale }: OverviewHeroProps) {
  const t = useTranslations('overview');
  const common = useTranslations('common');
  const runtimeT = useTranslations('runtime');
  const healthLabel = useHealthLabel();
  const account = useSession((state) => state.account);
  const canHealth = account?.capabilities.healthView === true;
  const canPlugins = account?.capabilities.pluginsView === true;
  const bootstrap = useBootstrap({ enabled: canPlugins });
  const health = useHostHealth(canHealth);
  const version = formatVersion(bootstrap.data?.brainVersion);
  const prefix = bootstrap.data?.apiPrefix ?? '—';

  const healthNode = !canHealth ? (
    <Text type="supporting" color="secondary">
      {t('healthPermissionMissing')}
    </Text>
  ) : health.data !== undefined ? (
    <StatusLabel label={healthLabel(health.data.status)} tone={healthDotTone(health.data.status)} />
  ) : health.error !== undefined ? (
    <HStack gap={2} vAlign="center" wrap="wrap">
      <Text type="supporting" color="secondary">
        {t('pulseUnavailable')}
      </Text>
      <Button label={common('retry')} variant="ghost" size="sm" onClick={() => void health.mutate()} />
    </HStack>
  ) : (
    <Skeleton width={140} height={16} />
  );

  return (
    <PageSection title={t('pulseTitle')} description={t('pulseDescription')} action={healthNode}>
      <VStack gap={4}>
        <AsyncSection
          isLoading={bootstrap.isLoading}
          isValidating={bootstrap.isValidating}
          error={bootstrap.error}
          hasData={bootstrap.data !== undefined}
          onRetry={() => void bootstrap.mutate()}
          skeleton={<LoadingSection rows={1} compact />}
        >
          <HStack gap={8} wrap="wrap">
            <VStack gap={0.5}>
              <Text type="supporting" color="secondary">
                {runtimeT('brainVersion')}
              </Text>
              <Text type="code" maxLines={1}>
                {version}
              </Text>
            </VStack>
            <VStack gap={0.5}>
              <Text type="supporting" color="secondary">
                {t('routePrefix')}
              </Text>
              <Text type="code" maxLines={1}>
                {prefix}
              </Text>
            </VStack>
          </HStack>
        </AsyncSection>
        <OverviewMetrics locale={locale} />
      </VStack>
    </PageSection>
  );
}
