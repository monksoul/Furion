'use client';

import type { ReactNode } from 'react';
import dynamic from 'next/dynamic';
import { useTranslations } from 'next-intl';
import { VStack } from '@astryxdesign/core/VStack';
import { Grid } from '@astryxdesign/core/Grid';
import { Heading } from '@astryxdesign/core/Heading';
import { Button } from '@astryxdesign/core/Button';
import { HStack } from '@astryxdesign/core/HStack';
import { Text } from '@astryxdesign/core/Text';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Card } from '@astryxdesign/core/Card';
import { Section } from '@astryxdesign/core/Section';
import { consoleHref } from '@/lib/api/base';
import { useAdminBase } from '@/lib/location';
import { goToQueryUrl } from '@/lib/query';
import { useMetrics } from '@/lib/api/hooks';
import { formatNumber } from '@/lib/format';
import { AsyncSection } from '@/components/common/AsyncSection';
import { LoadingSection } from '@/components/common/LoadingSection';
import { ObserveToolbar } from '@/components/observe/ObserveToolbar';

/** 图表只在客户端加载 */
const MetricsCharts = dynamic(() => import('@/components/observe/MetricsCharts'), {
  ssr: false,
  loading: () => <LoadingSection rows={4} compact />,
});

/** 指标视图属性 */
export interface MetricsViewProps {
  /** 当前语言 */
  locale: string;
}

/** 指标数值行 */
function MetricRow({ label, value, locale }: { label: string; value: number; locale: string }) {
  return (
    <MetadataListItem label={label}>
      <Text type="body" weight="medium" hasTabularNumbers>
        {formatNumber(value, locale)}
      </Text>
    </MetadataListItem>
  );
}

/** 指标子块 */
function MetricGroup({ title, description, children }: { title: string; description: string; children: ReactNode }) {
  return (
    <Card padding={4}>
      <VStack gap={3}>
        <VStack gap={0.5}>
          <Heading level={3}>{title}</Heading>
          <Text type="supporting" color="secondary">
            {description}
          </Text>
        </VStack>
        {children}
      </VStack>
    </Card>
  );
}

/** 投递、缓冲与看门狗指标 */
export function MetricsView({ locale }: MetricsViewProps) {
  const t = useTranslations('observe');
  const common = useTranslations('common');
  const base = useAdminBase(locale);
  const metrics = useMetrics();
  const data = metrics.data;
  return (
    <Section variant="transparent" padding={4}>
      <VStack gap={3} width="100%">
        <ObserveToolbar
          label={t('metricsView')}
          startContent={
            <Text type="supporting" color="secondary">
              {t('metricsSnapshotHint')}
            </Text>
          }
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
                <MetricGroup title={t('metricsEventDelivery')} description={t('metricsEventDeliveryDescription')}>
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
                </MetricGroup>
                <MetricGroup title={t('buffers')} description={t('buffersDescription')}>
                  <MetadataList>
                    <MetricRow label={t('eventsBuffer')} value={data.buffers.events} locale={locale} />
                    <MetricRow label={t('logsBuffer')} value={data.buffers.logs} locale={locale} />
                  </MetadataList>
                </MetricGroup>
                <MetricGroup title={t('watchdog')} description={t('watchdogDescription')}>
                  <Text type="supporting" color="secondary">
                    {t('watchdogSamplingHint')}
                  </Text>
                  <MetadataList>
                    <MetricRow label={t('timeouts')} value={data.watchdog.timeouts} locale={locale} />
                    <MetricRow label={t('activeGuards')} value={data.watchdog.activeGuards} locale={locale} />
                  </MetadataList>
                  <HStack>
                    <Button
                      label={t('watchdogDetail')}
                      variant="secondary"
                      size="sm"
                      onClick={() => goToQueryUrl(consoleHref(base, locale, 'observe?view=watchdog'))}
                    />
                  </HStack>
                </MetricGroup>
              </Grid>
              <MetricsCharts metrics={data} locale={locale} />
            </VStack>
          ) : null}
        </AsyncSection>
      </VStack>
    </Section>
  );
}
