'use client';

import { useTranslations } from 'next-intl';
import { Activity } from 'lucide-react';
import { CartesianGrid, Legend, ResponsiveContainer, Scatter, ScatterChart, Tooltip, XAxis, YAxis } from 'recharts';
import { useTheme } from '@astryxdesign/core/theme';
import { colorVars } from '@astryxdesign/core/theme/tokens.stylex';
import { dataVars } from '@astryxdesign/core/theme/dataTokens.stylex';
import { Card } from '@astryxdesign/core/Card';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { HStack } from '@astryxdesign/core/HStack';
import { Icon } from '@astryxdesign/core/Icon';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { useMediaQuery } from '@astryxdesign/core/hooks';
import type { HostTrend } from '@/lib/api/schemas';
import { formatPercent, formatTrendTime } from '@/lib/host-monitor';
import { REDUCED_MOTION_QUERY } from '@/lib/observability';
import { PageSection } from '@/components/common/PageSection';

/** 图表高度（像素） */
const CHART_HEIGHT = 140;
/** Recharts 的 cubic-bezier 缓动类型 */
type BezierEasing = `cubic-bezier(${number},${number},${number},${number})`;

/** 采样趋势图属性 */
export interface HostTrendChartProps {
  /** 采样趋势 */
  trend: HostTrend;
  /** 当前语言 */
  locale: string;
}

/** 趋势采样点 */
interface HostTrendPoint {
  /** 采样时刻文本 */
  time: string;
  /** CPU 使用率百分比 */
  cpu: number | null;
  /** 内存使用率百分比 */
  memory: number | null;
}

/** 趋势图悬浮提示属性 */
interface HostTrendTooltipProps {
  /** 是否激活 */
  active?: boolean;
  /** 命中数据 */
  payload?: ReadonlyArray<{ payload?: unknown }>;
  /** 全部采样点 */
  points: HostTrendPoint[];
  /** 当前语言 */
  locale: string;
  /** CPU 文案 */
  cpuLabel: string;
  /** 内存文案 */
  memoryLabel: string;
}

/** 趋势图悬浮提示 */
function HostTrendTooltip({ active, payload, points, locale, cpuLabel, memoryLabel }: HostTrendTooltipProps) {
  if (active !== true || payload === undefined || payload.length === 0) return null;
  const raw = payload[0]?.payload;
  const x = typeof raw === 'object' && raw !== null && 'x' in raw ? (raw as { x?: unknown }).x : undefined;
  const point = typeof x === 'number' ? points[Math.round(x)] : undefined;
  if (point === undefined) return null;
  return (
    <Card padding={2} elevation="med">
      <VStack gap={1}>
        <Text type="supporting" color="secondary" hasTabularNumbers>
          {point.time}
        </Text>
        <HStack gap={3} wrap="wrap">
          <Text type="body" weight="medium" hasTabularNumbers>
            {cpuLabel + ' ' + formatPercent(point.cpu, locale)}
          </Text>
          <Text type="body" weight="medium" hasTabularNumbers>
            {memoryLabel + ' ' + formatPercent(point.memory, locale)}
          </Text>
        </HStack>
      </VStack>
    </Card>
  );
}

/** 采样趋势图 */
export default function HostTrendChart({ trend, locale }: HostTrendChartProps) {
  const t = useTranslations('hostMonitor');
  const { token } = useTheme();
  const reduceMotion = useMediaQuery(REDUCED_MOTION_QUERY);
  const animationDuration = Number.parseFloat(token('--duration-medium'));
  const animationEasing = token('--ease-entrance') as BezierEasing;
  const points = trend.samples.map((sample) => ({
    time: formatTrendTime(sample.timestampUtc, locale),
    cpu: sample.cpuUsagePercent,
    memory: sample.memoryUsagePercent,
  }));
  const cpuPoints = points.flatMap((point, index) => (point.cpu === null ? [] : [{ x: index, y: point.cpu }]));
  const memoryPoints = points.flatMap((point, index) => (point.memory === null ? [] : [{ x: index, y: point.memory }]));
  const lastIndex = Math.max(points.length - 1, 0);
  const axisMaximum = Math.max(lastIndex, 1);
  const tickIndexes = [...new Set([0, Math.floor(lastIndex / 2), lastIndex])];
  const latest = trend.samples.at(-1);
  const cpuColor = colorVars['--color-text-primary'];
  const memoryColor = colorVars['--color-text-secondary'];

  return (
    <PageSection title={t('trendTitle')} description={t('trendDescription')}>
      {points.length === 0 ? (
        <EmptyState
          title={t('trendEmpty')}
          description={t('trendEmptyDescription')}
          icon={<Icon icon={Activity} size="lg" color="secondary" />}
          isCompact
        />
      ) : (
        <VStack gap={2} width="100%">
          <Text type="supporting" color="secondary">
            {t('chartSummary', {
              cpu: formatPercent(latest?.cpuUsagePercent, locale),
              memory: formatPercent(latest?.memoryUsagePercent, locale),
            })}
          </Text>
          <VStack aria-hidden width="100%">
            <ResponsiveContainer width="100%" height={CHART_HEIGHT}>
              <ScatterChart accessibilityLayer={false} margin={{ top: 8, right: 8, bottom: 0, left: 0 }}>
                <CartesianGrid stroke={dataVars['--color-data-neutral']} strokeDasharray="3 3" vertical={false} />
                <XAxis
                  type="number"
                  dataKey="x"
                  domain={[0, axisMaximum]}
                  ticks={tickIndexes}
                  allowDecimals={false}
                  tick={{ fill: dataVars['--color-data-neutral'], fontSize: 12 }}
                  tickLine={false}
                  axisLine={false}
                  tickFormatter={(value: number) => points[Math.round(value)]?.time ?? ''}
                />
                <YAxis
                  dataKey="y"
                  domain={[0, 100]}
                  ticks={[0, 25, 50, 75, 100]}
                  tick={{ fill: dataVars['--color-data-neutral'], fontSize: 12 }}
                  tickLine={false}
                  axisLine={false}
                  width={44}
                  tickFormatter={(value: number) => value + '%'}
                />
                <Tooltip
                  content={
                    <HostTrendTooltip
                      points={points}
                      locale={locale}
                      cpuLabel={t('cpuUsage')}
                      memoryLabel={t('memoryUsage')}
                    />
                  }
                />
                <Legend />
                <Scatter
                  data={cpuPoints}
                  name={t('cpuUsage')}
                  fill={cpuColor}
                  line={{ stroke: cpuColor, strokeWidth: 2 }}
                  lineType="joint"
                  lineJointType="monotone"
                  isAnimationActive={!reduceMotion}
                  animationDuration={animationDuration}
                  animationEasing={animationEasing}
                />
                <Scatter
                  data={memoryPoints}
                  name={t('memoryUsage')}
                  fill={memoryColor}
                  line={{ stroke: memoryColor, strokeWidth: 2, strokeDasharray: '4 4' }}
                  lineType="joint"
                  lineJointType="monotone"
                  isAnimationActive={!reduceMotion}
                  animationDuration={animationDuration}
                  animationEasing={animationEasing}
                />
              </ScatterChart>
            </ResponsiveContainer>
          </VStack>
          <Text type="supporting" color="secondary">
            {t('trendHint')}
          </Text>
        </VStack>
      )}
    </PageSection>
  );
}
