'use client';

import { useState } from 'react';
import dynamic from 'next/dynamic';
import { useTranslations } from 'next-intl';
import { Recycle } from 'lucide-react';
import { Button } from '@astryxdesign/core/Button';
import { HStack } from '@astryxdesign/core/HStack';
import { Icon } from '@astryxdesign/core/Icon';
import { Section } from '@astryxdesign/core/Section';
import { Switch } from '@astryxdesign/core/Switch';
import { Text } from '@astryxdesign/core/Text';
import { useToast } from '@astryxdesign/core/Toast';
import { VStack } from '@astryxdesign/core/VStack';
import { Grid } from '@astryxdesign/core/Grid';
import { useCollectGarbageMutation, useHostMonitor } from '@/lib/api/hooks';
import { AUTO_REFRESH_MS } from '@/lib/constants';
import { ApiError, errorMessageKey, errorNextStepKey } from '@/lib/errors';
import { formatDateTime } from '@/lib/format';
import { formatBytes } from '@/lib/host-monitor';
import { useSession } from '@/stores/session';
import { useDocumentVisible } from '@/hooks/use-document-visible';
import { useRefreshAfterWrite } from '@/hooks/use-refresh-after-write';
import { AsyncSection } from '@/components/common/AsyncSection';
import { Diagnostics } from '@/components/common/Diagnostics';
import { LoadingSection } from '@/components/common/LoadingSection';
import { HostApplicationSection } from './monitor/HostApplicationSection';
import { HostHardwareSection } from './monitor/HostHardwareSection';
import { HostSystemSection } from './monitor/HostSystemSection';

/** 图表只在客户端加载 */
const HostTrendChart = dynamic(() => import('./monitor/HostTrendChart'), {
  ssr: false,
  loading: () => <LoadingSection rows={4} compact />,
});

/** 宿主资源视图属性 */
export interface HostMonitorViewProps {
  /** 当前语言 */
  locale: string;
}

/** 宿主资源视图 */
export function HostMonitorView({ locale }: HostMonitorViewProps) {
  const t = useTranslations('hostMonitor');
  const rootT = useTranslations();
  const common = useTranslations('common');
  const toast = useToast();
  const refreshAfterWrite = useRefreshAfterWrite();
  const account = useSession((state) => state.account);
  const canCollectGarbage = account?.capabilities.hostCollectGarbage === true;
  const collect = useCollectGarbageMutation();
  const [autoRefresh, setAutoRefresh] = useState(true);
  const visible = useDocumentVisible();
  const monitor = useHostMonitor(true, autoRefresh && visible ? AUTO_REFRESH_MS : 0);
  const data = monitor.data;

  const collectGarbage = async (): Promise<void> => {
    try {
      const result = await collect.trigger();
      toast({
        type: 'info',
        uniqueID: 'host-collect-garbage',
        body: t('collectGarbageDone', {
          before: formatBytes(result.beforeBytes, locale),
          after: formatBytes(result.afterBytes, locale),
          duration: Math.round(result.durationMilliseconds),
        }),
      });
      await refreshAfterWrite(() => monitor.mutate());
    } catch (error) {
      const message =
        error instanceof ApiError && error.status === 409 ? (
          <VStack gap={0.5}>
            <Text type="body" weight="semibold">
              {rootT(errorMessageKey(error))}
            </Text>
            <Text type="supporting">{rootT(errorNextStepKey(error))}</Text>
            <Diagnostics error={error} />
          </VStack>
        ) : error instanceof ApiError ? (
          <VStack gap={0.5}>
            <Text type="body" weight="semibold">
              {rootT(errorMessageKey(error))}
            </Text>
            <Text type="supporting">{rootT(errorNextStepKey(error))}</Text>
            <Diagnostics error={error} />
          </VStack>
        ) : (
          t('collectGarbageFailed')
        );
      toast({ type: 'error', uniqueID: 'host-collect-garbage', body: message });
    }
  };

  const collectAction = canCollectGarbage ? (
    <Button
      label={t('collectGarbage')}
      variant="secondary"
      size="sm"
      icon={<Icon icon={Recycle} size="sm" />}
      clickAction={collectGarbage}
    />
  ) : null;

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
              <Section variant="transparent" padding={0}>
                <Grid columns={{ minWidth: 320, max: 2, repeat: 'fit' }} gap={4} align="stretch">
                  <HostSystemSection systemInfo={data.systemInfo} locale={locale} />
                  <HostApplicationSection
                    applicationInfo={data.applicationInfo}
                    locale={locale}
                    action={collectAction}
                  />
                </Grid>
              </Section>
              <HostTrendChart trend={data.trend} locale={locale} />
            </VStack>
          ) : null}
        </AsyncSection>
      </VStack>
    </Section>
  );
}
