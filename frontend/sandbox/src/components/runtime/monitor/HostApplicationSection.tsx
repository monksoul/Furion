'use client';

import type { ReactNode } from 'react';
import { useTranslations } from 'next-intl';
import { Cpu, HardDrive, MemoryStick } from 'lucide-react';
import { Badge } from '@astryxdesign/core/Badge';
import { HStack } from '@astryxdesign/core/HStack';
import { Icon } from '@astryxdesign/core/Icon';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import type { HostApplicationInfo } from '@/lib/api/schemas';
import { formatDateTime, formatVersion } from '@/lib/format';
import { formatBytes, formatBytesRate, formatPercent, formatUptime } from '@/lib/host-monitor';
import { PageSection } from '@/components/common/PageSection';
import { ExternalText } from '@/components/common/ExternalText';
import { HostTimeZoneValue } from './HostTimeZoneValue';

/** 应用信息区块属性 */
export interface HostApplicationSectionProps {
  /** 应用信息 */
  applicationInfo: HostApplicationInfo;
  /** 当前语言 */
  locale: string;
  /** 标题右侧动作 */
  action?: ReactNode;
}

/** 应用信息区块 */
export function HostApplicationSection({ applicationInfo, locale, action }: HostApplicationSectionProps) {
  const t = useTranslations('hostMonitor');
  const common = useTranslations('common');
  return (
    <PageSection title={t('applicationTitle')} description={t('applicationDescription')} action={action}>
      <MetadataList columns={1} label={{ position: 'start' }}>
        <MetadataListItem label={t('appVersion')}>
          <Text type="body" hasTabularNumbers>
            {formatVersion(applicationInfo.version)}
          </Text>
        </MetadataListItem>
        <MetadataListItem label={t('processPath')}>
          <Text type="code" wordBreak="break-all">
            {applicationInfo.processPath}
          </Text>
        </MetadataListItem>
        <MetadataListItem label={t('baseDirectory')}>
          <Text type="code" wordBreak="break-all">
            {applicationInfo.baseDirectory}
          </Text>
        </MetadataListItem>
        <MetadataListItem label={t('uptime')}>
          <Text type="body" hasTabularNumbers>
            {formatUptime(applicationInfo.uptimeSeconds, locale)}
          </Text>
        </MetadataListItem>
        <MetadataListItem label={t('startedAt')}>
          <Text type="body" hasTabularNumbers>
            {formatDateTime(applicationInfo.startedAtUtc, locale)}
          </Text>
        </MetadataListItem>
        <MetadataListItem label={t('processId')}>
          <Text type="body" hasTabularNumbers>
            {applicationInfo.processId}
          </Text>
        </MetadataListItem>
        <MetadataListItem label={t('resourceUsage')}>
          <HStack gap={2} vAlign="center" wrap="wrap">
            <Badge
              variant="neutral"
              icon={<Icon icon={Cpu} size="sm" />}
              label={t('appCpuUsage') + ' ' + formatPercent(applicationInfo.processCpuUsagePercent, locale)}
            />
            <Badge
              variant="neutral"
              icon={<Icon icon={MemoryStick} size="sm" />}
              label={t('appMemoryUsage') + ' ' + formatBytes(applicationInfo.processWorkingSetBytes, locale)}
            />
            <Badge
              variant="neutral"
              icon={<Icon icon={HardDrive} size="sm" />}
              label={
                t('appDiskIo') +
                ' ' +
                formatBytesRate(
                  applicationInfo.processDiskReadBytesPerSecond === null ||
                    applicationInfo.processDiskWriteBytesPerSecond === null
                    ? null
                    : applicationInfo.processDiskReadBytesPerSecond + applicationInfo.processDiskWriteBytesPerSecond,
                  locale,
                )
              }
            />
          </HStack>
        </MetadataListItem>
        <MetadataListItem label={t('localAddresses')}>
          {applicationInfo.localAddresses.length === 0 ? (
            <Text type="supporting" color="secondary">
              {t('noAddresses')}
            </Text>
          ) : (
            <VStack gap={1}>
              {applicationInfo.localAddresses.map((item) => (
                <HStack key={item.address} gap={2} vAlign="center" wrap="wrap">
                  <Text type="code">{item.address}</Text>
                  <Text type="supporting" color="secondary">
                    {item.family} · {item.interfaceName}
                  </Text>
                </HStack>
              ))}
            </VStack>
          )}
        </MetadataListItem>
        <MetadataListItem label={t('listeningAddresses')}>
          {applicationInfo.listeningAddresses.length === 0 ? (
            <Text type="supporting" color="secondary">
              {t('noAddresses')}
            </Text>
          ) : (
            <VStack gap={1}>
              {applicationInfo.listeningAddresses.map((address) => (
                <ExternalText key={address} value={address} newTabLabel={common('openInNewTab')} />
              ))}
            </VStack>
          )}
        </MetadataListItem>
        <MetadataListItem label={t('appTimeZone')}>
          <Text type="supporting">
            <HostTimeZoneValue zone={applicationInfo.timeZone} />
          </Text>
        </MetadataListItem>
      </MetadataList>
    </PageSection>
  );
}
