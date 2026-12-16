'use client';

import { useTranslations } from 'next-intl';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Text } from '@astryxdesign/core/Text';
import type { HostSystemInfo } from '@/lib/api/schemas';
import { formatUptime } from '@/lib/host-monitor';
import { PageSection } from '@/components/common/PageSection';
import { HostTimeZoneValue } from './HostTimeZoneValue';

/** 系统信息区块属性 */
export interface HostSystemSectionProps {
  /** 系统信息 */
  systemInfo: HostSystemInfo;
  /** 当前语言 */
  locale: string;
}

/** 系统信息区块 */
export function HostSystemSection({ systemInfo, locale }: HostSystemSectionProps) {
  const t = useTranslations('hostMonitor');
  return (
    <PageSection title={t('systemTitle')} description={t('systemDescription')}>
      <MetadataList columns={1} label={{ position: 'start' }}>
        <MetadataListItem label={t('operatingSystem')}>
          <Text type="body">{systemInfo.operatingSystem}</Text>
        </MetadataListItem>
        <MetadataListItem label={t('kernelVersion')}>
          <Text type="code" wordBreak="break-all">
            {systemInfo.kernelVersion ?? '—'}
          </Text>
        </MetadataListItem>
        <MetadataListItem label={t('architecture')}>
          <Text type="body">{systemInfo.architecture}</Text>
        </MetadataListItem>
        <MetadataListItem label={t('hostName')}>
          <Text type="code" wordBreak="break-all">
            {systemInfo.hostName}
          </Text>
        </MetadataListItem>
        <MetadataListItem label={t('systemBitness')}>
          <Text type="body">{systemInfo.is64BitOperatingSystem ? t('bit64') : t('bit32')}</Text>
        </MetadataListItem>
        <MetadataListItem label={t('systemUptime')}>
          <Text type="body" hasTabularNumbers>
            {formatUptime(systemInfo.uptimeSeconds, locale)}
          </Text>
        </MetadataListItem>
        <MetadataListItem label={t('environment')}>
          <Text type="body">{systemInfo.environment}</Text>
        </MetadataListItem>
        <MetadataListItem label={t('dotNetVersion')}>
          <Text type="body" hasTabularNumbers>
            {systemInfo.dotNetVersion}
          </Text>
        </MetadataListItem>
        <MetadataListItem label={t('runtime')}>
          <Text type="body">{systemInfo.runtime}</Text>
        </MetadataListItem>
        <MetadataListItem label={t('runtimeIdentifier')}>
          <Text type="code">{systemInfo.runtimeIdentifier}</Text>
        </MetadataListItem>
        <MetadataListItem label={t('systemTimeZone')}>
          <Text type="supporting">
            <HostTimeZoneValue zone={systemInfo.timeZone} />
          </Text>
        </MetadataListItem>
      </MetadataList>
    </PageSection>
  );
}
