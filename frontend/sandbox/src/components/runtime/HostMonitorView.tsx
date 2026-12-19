'use client';

import { useState, type CSSProperties } from 'react';
import dynamic from 'next/dynamic';
import { useTranslations } from 'next-intl';
import { Button } from '@astryxdesign/core/Button';
import { HStack } from '@astryxdesign/core/HStack';
import { Section } from '@astryxdesign/core/Section';
import { Switch } from '@astryxdesign/core/Switch';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { Grid } from '@astryxdesign/core/Grid';
import { useHostMonitor } from '@/lib/api/hooks';
import { formatDateTime } from '@/lib/format';
import { useDocumentVisible } from '@/hooks/use-document-visible';
import { AsyncSection } from '@/components/common/AsyncSection';
import { LoadingSection } from '@/components/common/LoadingSection';
import { HostApplicationSection } from './monitor/HostApplicationSection';
import { HostHardwareSection } from './monitor/HostHardwareSection';
import { HostSystemSection } from './monitor/HostSystemSection';

/** 图表只在客户端加载 */
const HostTrendChart = dynamic(() => import('./monitor/HostTrendChart'), {
  ssr: false,
  loading: () => <LoadingSection rows={4} compact />,
});

/** 快照刷新间隔（毫秒） */
const MONITOR_REFRESH_MS = 3000;

/** 系统和应用信息 Grid 样式 */
const SYSTEM_GRID_STYLE = {
  '--container-padding-block-start': '0px',
  '--container-padding-block-end': '0px',
} as CSSProperties;

/** 宿主资源视图属性 */
export interface HostMonitorViewProps {
  /** 当前语言 */
  locale: string;
}

/** 宿主资源视图 */
export function HostMonitorView({ locale }: HostMonitorViewProps) {
  const t = useTranslations('hostMonitor');
  const common = useTranslations('common');
  const [autoRefresh, setAutoRefresh] = useState(true);
  const visible = useDocumentVisible();
  const monitor = useHostMonitor(true, autoRefresh && visible ? MONITOR_REFRESH_MS : 0);
  const data = monitor.data;

  return (
    <Section variant="transparent" padding={4}>
      <VStack gap={4} width="100%">
        <HStack gap={3} justify="between" vAlign="center" wrap="wrap">
          <Text type="supporting" color="secondary">
            {data !== undefined
              ? t('sampledAt', { time: formatDateTime(data.hardware.sampledAtUtc, locale) })
              : t('subtitle')}
          </Text>
          <HStack gap={3} vAlign="center" wrap="wrap">
            <Switch label={t('autoRefresh')} value={autoRefresh} onChange={setAutoRefresh} size="sm" />
            <Button
              label={common('refresh')}
              variant="secondary"
              size="sm"
              onClick={() => {
                void monitor.mutate();
              }}
            />
          </HStack>
        </HStack>
        <AsyncSection
          isLoading={monitor.isLoading}
          isValidating={monitor.isValidating}
          error={monitor.error}
          hasData={data !== undefined}
          onRetry={() => void monitor.mutate()}
          skeleton={<LoadingSection rows={6} compact />}
        >
          {data !== undefined ? (
            <VStack gap={5} width="100%">
              <HostHardwareSection hardware={data.hardware} locale={locale} />
              <Grid
                columns={{ minWidth: 320, max: 2, repeat: 'fit' }}
                gap={4}
                align="stretch"
                style={SYSTEM_GRID_STYLE}
              >
                <HostSystemSection systemInfo={data.systemInfo} locale={locale} />
                <HostApplicationSection applicationInfo={data.applicationInfo} locale={locale} />
              </Grid>
              <HostTrendChart trend={data.trend} locale={locale} />
            </VStack>
          ) : null}
        </AsyncSection>
      </VStack>
    </Section>
  );
}
