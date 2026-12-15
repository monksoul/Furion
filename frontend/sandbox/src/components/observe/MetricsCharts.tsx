'use client';

import { useTranslations } from 'next-intl';
import { BarChart3 } from 'lucide-react';
import { Bar, BarChart, CartesianGrid, ResponsiveContainer, Tooltip, XAxis, YAxis } from 'recharts';
import { useTheme } from '@astryxdesign/core/theme';
import { colorVars, radiusVars, shadowVars } from '@astryxdesign/core/theme/tokens.stylex';
import { dataVars } from '@astryxdesign/core/theme/dataTokens.stylex';
import { VStack } from '@astryxdesign/core/VStack';
import { Card } from '@astryxdesign/core/Card';
import { Heading } from '@astryxdesign/core/Heading';
import { Text } from '@astryxdesign/core/Text';
import { Icon } from '@astryxdesign/core/Icon';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { useMediaQuery } from '@astryxdesign/core/hooks';
import { REDUCED_MOTION_QUERY } from '@/lib/observability';
import { formatNumber } from '@/lib/format';
import type { Metrics } from '@/lib/api/schemas';

/** 图表高度（像素） */
const CHART_HEIGHT = 220;
/** 柱体圆角（像素） */
const BAR_RADIUS = 6;
/** 柱体最大宽度（像素） */
const BAR_MAX_WIDTH = 56;
/** Recharts 的 cubic-bezier 缓动类型 */
type BezierEasing = `cubic-bezier(${number},${number},${number},${number})`;

/** 指标图表属性 */
export interface MetricsChartsProps {
  /** 指标快照 */
  metrics: Metrics;
  /** 当前语言 */
  locale: string;
}

/** 投递结果与缓冲占用图表 */
export default function MetricsCharts({ metrics, locale }: MetricsChartsProps) {
  const t = useTranslations('observe');
  const { token } = useTheme();
  const reduceMotion = useMediaQuery(REDUCED_MOTION_QUERY);
  const barNeutral = dataVars['--color-data-gray-4'];
  const barFailure = dataVars['--color-data-categorical-red'];
  const animationDuration = Number.parseFloat(token('--duration-medium'));
  const animationEasing = token('--ease-entrance') as BezierEasing;
  const tooltipStyle = {
    background: colorVars['--color-background-surface'],
    color: colorVars['--color-text-primary'],
    border: '1px solid ' + colorVars['--color-border'],
    borderRadius: radiusVars['--radius-element'],
    boxShadow: shadowVars['--shadow-med'],
  } as const;

  const delivery = [
    { name: t('published'), value: metrics.eventDelivery.published, fill: barNeutral },
    { name: t('delivered'), value: metrics.eventDelivery.delivered, fill: barNeutral },
    { name: t('failed'), value: metrics.eventDelivery.failed, fill: barFailure },
    { name: t('canceled'), value: metrics.eventDelivery.canceled, fill: barNeutral },
  ];
  const buffers = [
    { name: t('eventsBuffer'), value: metrics.buffers.events, fill: barNeutral },
    { name: t('logsBuffer'), value: metrics.buffers.logs, fill: barNeutral },
    { name: t('timeouts'), value: metrics.watchdog.timeouts, fill: barNeutral },
    { name: t('activeGuards'), value: metrics.watchdog.activeGuards, fill: barNeutral },
  ];
  const hasDelivery = delivery.some((entry) => entry.value > 0);
  const hasBuffers = buffers.some((entry) => entry.value > 0);
  const deliverySummary = delivery.map((entry) => entry.name + ' ' + formatNumber(entry.value, locale)).join(' · ');
  const buffersSummary = buffers.map((entry) => entry.name + ' ' + formatNumber(entry.value, locale)).join(' · ');

  return (
    <VStack gap={4} width="100%">
      <Card padding={4}>
        <VStack gap={3}>
          <Heading level={3}>{t('chartDelivery')}</Heading>
          {hasDelivery ? (
            <>
              <VStack aria-hidden>
                <ResponsiveContainer width="100%" height={CHART_HEIGHT}>
                  <BarChart
                    accessibilityLayer={false}
                    data={delivery}
                    margin={{ top: 12, right: 8, bottom: 4, left: 0 }}
                  >
                    <CartesianGrid stroke={dataVars['--color-data-neutral']} strokeDasharray="3 3" vertical={false} />
                    <XAxis
                      dataKey="name"
                      tick={{ fill: dataVars['--color-data-neutral'], fontSize: 12 }}
                      axisLine={false}
                      tickLine={false}
                    />
                    <YAxis
                      tick={{ fill: dataVars['--color-data-neutral'], fontSize: 12 }}
                      allowDecimals={false}
                      axisLine={false}
                      tickLine={false}
                      width={32}
                    />
                    <Tooltip contentStyle={tooltipStyle} />
                    <Bar
                      dataKey="value"
                      radius={[BAR_RADIUS, BAR_RADIUS, 0, 0]}
                      maxBarSize={BAR_MAX_WIDTH}
                      isAnimationActive={!reduceMotion}
                      animationDuration={animationDuration}
                      animationEasing={animationEasing}
                    />
                  </BarChart>
                </ResponsiveContainer>
              </VStack>
              <Text type="supporting" color="secondary">
                {deliverySummary}
              </Text>
            </>
          ) : (
            <EmptyState
              title={t('noDelivery')}
              description={t('noDeliveryDescription')}
              icon={<Icon icon={BarChart3} size="lg" color="secondary" />}
              isCompact
            />
          )}
        </VStack>
      </Card>
      <Card padding={4}>
        <VStack gap={3}>
          <Heading level={3}>{t('chartBuffers')}</Heading>
          {hasBuffers ? (
            <>
              <VStack aria-hidden>
                <ResponsiveContainer width="100%" height={CHART_HEIGHT}>
                  <BarChart
                    accessibilityLayer={false}
                    data={buffers}
                    margin={{ top: 12, right: 8, bottom: 4, left: 0 }}
                  >
                    <CartesianGrid stroke={dataVars['--color-data-neutral']} strokeDasharray="3 3" vertical={false} />
                    <XAxis
                      dataKey="name"
                      tick={{ fill: dataVars['--color-data-neutral'], fontSize: 12 }}
                      axisLine={false}
                      tickLine={false}
                    />
                    <YAxis
                      tick={{ fill: dataVars['--color-data-neutral'], fontSize: 12 }}
                      allowDecimals={false}
                      axisLine={false}
                      tickLine={false}
                      width={32}
                    />
                    <Tooltip contentStyle={tooltipStyle} />
                    <Bar
                      dataKey="value"
                      radius={[BAR_RADIUS, BAR_RADIUS, 0, 0]}
                      maxBarSize={BAR_MAX_WIDTH}
                      isAnimationActive={!reduceMotion}
                      animationDuration={animationDuration}
                      animationEasing={animationEasing}
                    />
                  </BarChart>
                </ResponsiveContainer>
              </VStack>
              <Text type="supporting" color="secondary">
                {buffersSummary}
              </Text>
              <Text type="supporting" color="secondary">
                {t('chartSamplingHint')}
              </Text>
            </>
          ) : (
            <EmptyState
              title={t('noBuffers')}
              description={t('noBuffersDescription')}
              icon={<Icon icon={BarChart3} size="lg" color="secondary" />}
              isCompact
            />
          )}
        </VStack>
      </Card>
    </VStack>
  );
}
