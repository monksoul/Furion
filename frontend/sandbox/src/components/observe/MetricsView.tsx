'use client';

import dynamic from 'next/dynamic';
import { useTranslations } from 'next-intl';
import { VStack } from '@astryxdesign/core/VStack';
import { Grid } from '@astryxdesign/core/Grid';
import { Card } from '@astryxdesign/core/Card';
import { Heading } from '@astryxdesign/core/Heading';
import { Text } from '@astryxdesign/core/Text';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { useMetrics } from '@/lib/api/hooks';
import { formatNumber } from '@/lib/format';
import { AsyncSection } from '@/components/common/AsyncSection';
import { LoadingSection } from '@/components/common/LoadingSection';
import { ObserveToolbar } from '@/components/observe/ObserveToolbar';

/** 图表只在客户端加载，首屏显示加载占位。 */
const MetricsCharts = dynamic(() => import('@/components/observe/MetricsCharts'), {
  ssr: false,
  loading: () => <LoadingSection rows={4} compact />
});

/** 指标视图属性。 */
export interface MetricsViewProps {
  /** 当前语言，用于数字格式化。 */
  locale: string;
}

/** 指标卡片里的一行数值。 */
function MetricRow({ label, value, locale }: { label: string; value: number; locale: string }) {
  return (
    <MetadataListItem label={label}>
      <Text type="body" hasTabularNumbers>{formatNumber(value, locale)}</Text>
    </MetadataListItem>
  );
}

/**
 * 投递、缓冲与看门狗指标
 *
 * 三组指标各占一张卡片，组内用键值行展示；图表在客户端单独加载。
 * 指标是查询时刻的快照，看门狗超时为保留的采样计数；首屏失败显示可重试错误。
 */
export function MetricsView({ locale }: MetricsViewProps) {
  const t = useTranslations('observe');
  const common = useTranslations('common');
  const metrics = useMetrics();
  const data = metrics.data;
  return (
    <VStack gap={4} width="100%">
      <ObserveToolbar
        label={t('metricsView')}
        startContent={<Text type="supporting" color="secondary">{t('metricsSnapshotHint')}</Text>}
        refreshLabel={common('refresh')}
        isRefreshing={metrics.isValidating}
        onRefresh={() => void metrics.mutate()}
      />
      <AsyncSection
        isLoading={metrics.isLoading}
        isValidating={metrics.isValidating}
        error={metrics.error}
        hasData={data !== undefined}
        onRetry={() => void metrics.mutate()}
        skeleton={<LoadingSection rows={6} compact />}
      >
        {data !== undefined ? (
          <VStack gap={5} width="100%">
            <Grid columns={{ minWidth: 280, max: 3, repeat: 'fit' }} gap={4} align="stretch">
              <Card padding={5}>
                <VStack gap={3}>
                  <VStack gap={0.5}>
                    <Heading level={2}>{t('metricsEventDelivery')}</Heading>
                    <Text type="supporting" color="secondary">{t('metricsEventDeliveryDescription')}</Text>
                  </VStack>
                  <Grid columns={{ minWidth: 120, max: 2, repeat: 'fit' }} gap={4} align="start">
                    <MetadataList>
                      <MetricRow label={t('published')} value={data.eventDelivery.published} locale={locale} />
                      <MetricRow label={t('delivered')} value={data.eventDelivery.delivered} locale={locale} />
                    </MetadataList>
                    <MetadataList>
                      <MetricRow label={t('failed')} value={data.eventDelivery.failed} locale={locale} />
                      <MetricRow label={t('canceled')} value={data.eventDelivery.canceled} locale={locale} />
                    </MetadataList>
                    <MetadataList>
                      <MetricRow label={t('handlers')} value={data.eventDelivery.handlers} locale={locale} />
                      <MetricRow label={t('partitions')} value={data.eventDelivery.partitions} locale={locale} />
                    </MetadataList>
                  </Grid>
                </VStack>
              </Card>
              <Card padding={5}>
                <VStack gap={3}>
                  <VStack gap={0.5}>
                    <Heading level={2}>{t('buffers')}</Heading>
                    <Text type="supporting" color="secondary">{t('buffersDescription')}</Text>
                  </VStack>
                  <MetadataList>
                    <MetricRow label={t('eventsBuffer')} value={data.buffers.events} locale={locale} />
                    <MetricRow label={t('logsBuffer')} value={data.buffers.logs} locale={locale} />
                  </MetadataList>
                </VStack>
              </Card>
              <Card padding={5}>
                <VStack gap={3}>
                  <VStack gap={0.5}>
                    <Heading level={2}>{t('watchdog')}</Heading>
                    <Text type="supporting" color="secondary">{t('watchdogDescription')}</Text>
                  </VStack>
                  <Text type="supporting" color="secondary">{t('watchdogSamplingHint')}</Text>
                  <MetadataList>
                    <MetricRow label={t('timeouts')} value={data.watchdog.timeouts} locale={locale} />
                    <MetricRow label={t('activeGuards')} value={data.watchdog.activeGuards} locale={locale} />
                  </MetadataList>
                </VStack>
              </Card>
            </Grid>
            <MetricsCharts metrics={data} locale={locale} />
          </VStack>
        ) : null}
      </AsyncSection>
    </VStack>
  );
}
