'use client';

import { useTranslations } from 'next-intl';
import { HeartPulse, RefreshCw } from 'lucide-react';
import { Button } from '@astryxdesign/core/Button';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { HStack } from '@astryxdesign/core/HStack';
import { Icon } from '@astryxdesign/core/Icon';
import { Heading } from '@astryxdesign/core/Heading';
import { Section } from '@astryxdesign/core/Section';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { usePluginHealth } from '@/lib/api/hooks';
import { formatDateTime } from '@/lib/format';
import { HealthChecks } from '@/components/common/health/HealthChecks';

/** 插件详情健康分区属性 */
interface PluginHealthPanelProps {
  /** 插件 ID */
  pluginId: string;
  /** 当前语言 */
  locale: string;
  /** 插件是否在运行 */
  isRunning: boolean;
}

/** 插件详情页的健康分区 */
export function PluginHealthPanel({ pluginId, locale, isRunning }: PluginHealthPanelProps) {
  const t = useTranslations('plugins');
  const common = useTranslations('common');
  const health = usePluginHealth(isRunning ? pluginId : null);

  return (
    <Section variant="transparent" padding={4}>
      <VStack gap={3}>
        <HStack gap={2} vAlign="start" justify="between" wrap="wrap" width="100%">
          <VStack gap={1}>
            <Heading level={3} accessibilityLevel={2}>
              {t('health')}
            </Heading>
            {health.data !== undefined ? (
              <Text type="supporting" color="secondary">
                {t('healthCheckedAt') + ': ' + formatDateTime(health.data.checkedAtUtc, locale)}
              </Text>
            ) : null}
          </VStack>
          {isRunning ? (
            <Button
              label={common('refresh')}
              variant="secondary"
              size="sm"
              icon={<Icon icon={RefreshCw} size="sm" />}
              isLoading={health.isValidating}
              onClick={() => void health.mutate()}
            />
          ) : null}
        </HStack>
        {isRunning ? (
          <HealthChecks
            variant="list"
            status={health.data?.status}
            checks={health.data?.checks ?? []}
            locale={locale}
            empty={
              <EmptyState
                title={t('healthEmptyTitle')}
                description={t('healthEmptyDescription')}
                icon={<Icon icon={HeartPulse} size="lg" color="secondary" />}
                isCompact
              />
            }
            error={health.error}
            isLoading={health.isLoading}
            isValidating={health.isValidating}
            hasData={health.data !== undefined}
            isEmpty={(health.data?.checks.length ?? 0) === 0}
            onRetry={() => void health.mutate()}
            loadingRows={3}
            sourceLabels={{ kernel: t('kernelCheck'), plugin: t('pluginCheck') }}
          />
        ) : (
          <EmptyState
            title={t('healthNotRunning')}
            description={t('healthNotRunningDescription')}
            icon={<Icon icon={HeartPulse} size="lg" color="secondary" />}
            isCompact
          />
        )}
      </VStack>
    </Section>
  );
}
