'use client';

import { useTranslations } from 'next-intl';
import { Cpu, Database, HardDrive, Layers, ListChecks, MemoryStick } from 'lucide-react';
import { Grid } from '@astryxdesign/core/Grid';
import { Heading } from '@astryxdesign/core/Heading';
import { Icon } from '@astryxdesign/core/Icon';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import type { HostHardwareInfo } from '@/lib/api/schemas';
import { formatNumber } from '@/lib/format';
import { formatBytes, formatBytesRate, formatPercent } from '@/lib/host-monitor';
import { MetricTile } from '@/components/common/MetricTile';
import { PageSection } from '@/components/common/PageSection';
import { HostDiskList } from './HostDiskList';

/** 硬件资源区块属性 */
export interface HostHardwareSectionProps {
  /** 硬件资源读数 */
  hardware: HostHardwareInfo;
  /** 当前语言 */
  locale: string;
}

/** 硬件资源区块 */
export function HostHardwareSection({ hardware, locale }: HostHardwareSectionProps) {
  const t = useTranslations('hostMonitor');
  return (
    <PageSection title={t('overviewTitle')} description={t('overviewDescription')}>
      <VStack gap={5} width="100%">
        <Grid columns={{ minWidth: 180, max: 6, repeat: 'fit' }} gap={3} align="stretch">
          <MetricTile
            label={t('cpuUsage')}
            value={formatPercent(hardware.cpuUsagePercent, locale)}
            hint={hardware.cpuUsagePercent === null ? t('sampling') : t('cpuHint')}
            icon={<Icon icon={Cpu} size="sm" color="secondary" />}
          />
          <MetricTile
            label={t('diskIo')}
            value={formatBytesRate(
              hardware.diskReadBytesPerSecond === null || hardware.diskWriteBytesPerSecond === null
                ? null
                : hardware.diskReadBytesPerSecond + hardware.diskWriteBytesPerSecond,
              locale,
            )}
            hint={
              hardware.diskReadBytesPerSecond === null || hardware.diskWriteBytesPerSecond === null
                ? t('sampling')
                : t('diskIoDetail', {
                    read: formatBytesRate(hardware.diskReadBytesPerSecond, locale),
                    write: formatBytesRate(hardware.diskWriteBytesPerSecond, locale),
                  })
            }
            icon={<Icon icon={HardDrive} size="sm" color="secondary" />}
          />
          <MetricTile
            label={t('memoryUsage')}
            value={formatPercent(hardware.memoryUsagePercent, locale)}
            hint={
              hardware.usedMemoryBytes !== null && hardware.totalMemoryBytes !== null
                ? t('memoryDetail', {
                    used: formatBytes(hardware.usedMemoryBytes, locale),
                    total: formatBytes(hardware.totalMemoryBytes, locale),
                  })
                : t('unavailable')
            }
            icon={<Icon icon={MemoryStick} size="sm" color="secondary" />}
          />
          <MetricTile
            label={t('processors')}
            value={
              hardware.physicalCores === null
                ? t('processorsLogicalOnly', { logical: formatNumber(hardware.logicalProcessors, locale) })
                : t('processorsSummary', {
                    physical: formatNumber(hardware.physicalCores, locale),
                    logical: formatNumber(hardware.logicalProcessors, locale),
                  })
            }
            icon={<Icon icon={Layers} size="sm" color="secondary" />}
          />
          <MetricTile
            label={t('totalMemory')}
            value={formatBytes(hardware.totalMemoryBytes, locale)}
            icon={<Icon icon={Database} size="sm" color="secondary" />}
          />
          <MetricTile
            label={t('processCount')}
            value={hardware.processCount === null ? '—' : formatNumber(hardware.processCount, locale)}
            hint={hardware.processCount === null ? t('unavailable') : undefined}
            icon={<Icon icon={ListChecks} size="sm" color="secondary" />}
          />
        </Grid>
        <VStack gap={2} width="100%">
          <VStack gap={0.5}>
            <Heading level={3}>{t('diskTitle')}</Heading>
            <Text type="supporting" color="secondary">
              {t('diskDescription')}
            </Text>
          </VStack>
          <HostDiskList disks={hardware.disks} locale={locale} />
        </VStack>
      </VStack>
    </PageSection>
  );
}
