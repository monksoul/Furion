'use client';

import { useState } from 'react';
import { useTranslations } from 'next-intl';
import { Cpu, HardDrive, MemoryStick } from 'lucide-react';
import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { HStack } from '@astryxdesign/core/HStack';
import { Icon } from '@astryxdesign/core/Icon';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Switch } from '@astryxdesign/core/Switch';
import { Text } from '@astryxdesign/core/Text';
import { usePluginProcess } from '@/lib/api/hooks';
import { AUTO_REFRESH_MS } from '@/lib/constants';
import { formatDateTime } from '@/lib/format';
import { formatBytes, formatBytesRate, formatPercent, formatUptime } from '@/lib/host-monitor';
import { useDocumentVisible } from '@/hooks/use-document-visible';
import { AsyncSection } from '@/components/common/AsyncSection';
import { LoadingSection } from '@/components/common/LoadingSection';
import { PluginDetailCard } from '@/components/plugins/detail/PluginDetailCard';

/** 插件进程信息属性 */
export interface PluginProcessCardProps {
  /** 插件 ID */
  pluginId: string;
  /** 插件是否在运行 */
  isRunning: boolean;
  /** 当前语言 */
  locale: string;
}

/** 插件进程信息 */
export function PluginProcessCard({ pluginId, isRunning, locale }: PluginProcessCardProps) {
  const t = useTranslations('plugins');
  const common = useTranslations('common');
  const [autoRefresh, setAutoRefresh] = useState(true);
  const visible = useDocumentVisible();
  const process = usePluginProcess(isRunning ? pluginId : null, autoRefresh && visible ? AUTO_REFRESH_MS : 0);
  const notRunning = !isRunning || process.error?.isNotFound === true;
  const runtime = notRunning ? undefined : process.data;
  return (
    <PluginDetailCard
      title={t('processInfo')}
      description={t('processInfoDescription')}
      action={
        <HStack gap={2} vAlign="center" wrap="wrap">
          <Switch
            label={t('autoRefresh')}
            value={autoRefresh}
            onChange={setAutoRefresh}
            size="sm"
            labelTooltip={t('autoRefreshHint')}
          />
          <Button label={common('refresh')} variant="secondary" size="sm" onClick={() => void process.mutate()} />
        </HStack>
      }
    >
      <AsyncSection
        isLoading={process.isLoading}
        isValidating={process.isValidating}
        error={notRunning ? undefined : process.error}
        hasData={runtime !== undefined}
        isEmpty={notRunning && runtime === undefined}
        onRetry={() => void process.mutate()}
        skeleton={<LoadingSection rows={4} compact />}
        empty={
          <EmptyState
            title={t('processNotRunning')}
            description={t('processNotRunningDescription')}
            icon={<Icon icon={Cpu} size="lg" color="secondary" />}
            isCompact
          />
        }
      >
        {runtime === undefined ? null : (
          <MetadataList columns={1} label={{ position: 'start' }}>
            <MetadataListItem label={t('processUptime')}>
              <Text type="body" hasTabularNumbers>
                {formatUptime(runtime.uptimeSeconds, locale)}
              </Text>
            </MetadataListItem>
            <MetadataListItem label={t('processStartedAt')}>
              <Text type="body" hasTabularNumbers>
                {formatDateTime(runtime.startedAtUtc, locale)}
              </Text>
            </MetadataListItem>
            <MetadataListItem label={t('processId')}>
              <Text type="body" hasTabularNumbers>
                {runtime.processId}
              </Text>
            </MetadataListItem>
            <MetadataListItem label={t('processResourceUsage')}>
              <HStack gap={2} vAlign="center" wrap="wrap">
                <Badge
                  variant="neutral"
                  icon={<Icon icon={Cpu} size="sm" />}
                  label={t('processCpuUsage') + ' ' + formatPercent(runtime.cpuUsagePercent, locale)}
                />
                <Badge
                  variant="neutral"
                  icon={<Icon icon={MemoryStick} size="sm" />}
                  label={t('processMemoryUsage') + ' ' + formatBytes(runtime.workingSetBytes, locale)}
                />
                <Badge
                  variant="neutral"
                  icon={<Icon icon={HardDrive} size="sm" />}
                  label={
                    t('processDiskIo') +
                    ' ' +
                    formatBytesRate(
                      runtime.diskReadBytesPerSecond === null || runtime.diskWriteBytesPerSecond === null
                        ? null
                        : runtime.diskReadBytesPerSecond + runtime.diskWriteBytesPerSecond,
                      locale,
                    )
                  }
                />
              </HStack>
            </MetadataListItem>
          </MetadataList>
        )}
      </AsyncSection>
    </PluginDetailCard>
  );
}
