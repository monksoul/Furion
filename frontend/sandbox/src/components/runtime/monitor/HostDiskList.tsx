'use client';

import { useTranslations } from 'next-intl';
import { HStack } from '@astryxdesign/core/HStack';
import { ProgressBar } from '@astryxdesign/core/ProgressBar';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import type { HostDisk } from '@/lib/api/schemas';
import { driveTypeKey } from '@/lib/enums';
import { formatBytes, formatPercent } from '@/lib/host-monitor';

/** 磁盘卷列表属性 */
export interface HostDiskListProps {
  /** 磁盘卷列表 */
  disks: HostDisk[];
  /** 当前语言 */
  locale: string;
}

/** 单个磁盘卷行属性 */
interface HostDiskItemProps {
  /** 磁盘卷 */
  disk: HostDisk;
  /** 当前语言 */
  locale: string;
}

/** 单个磁盘卷行 */
function HostDiskItem({ disk, locale }: HostDiskItemProps) {
  const t = useTranslations('hostMonitor');
  const name = disk.mountPoint.length > 0 ? disk.mountPoint : disk.name;
  const variant = disk.usagePercent >= 90 ? 'error' : disk.usagePercent >= 80 ? 'warning' : 'accent';
  return (
    <VStack gap={1}>
      <HStack gap={2} justify="between" vAlign="center" wrap="wrap">
        <VStack gap={0.5}>
          <Text type="body" weight="semibold">
            {name}
          </Text>
          <Text type="supporting" color="secondary">
            {t('diskMeta', {
              fileSystem: disk.fileSystem.length > 0 ? disk.fileSystem : '—',
              driveType: t(driveTypeKey(disk.driveType)),
            })}
          </Text>
        </VStack>
        <Text type="body" weight="medium" hasTabularNumbers>
          {formatPercent(disk.usagePercent, locale)}
        </Text>
      </HStack>
      <ProgressBar label={name} value={Math.min(Math.max(disk.usagePercent, 0), 100)} variant={variant} isLabelHidden />
      <Text type="supporting" color="secondary">
        {t('diskDetail', {
          used: formatBytes(disk.usedBytes, locale),
          available: formatBytes(disk.availableBytes, locale),
          total: formatBytes(disk.totalBytes, locale),
        })}
      </Text>
    </VStack>
  );
}

/** 磁盘卷列表 */
export function HostDiskList({ disks, locale }: HostDiskListProps) {
  const t = useTranslations('hostMonitor');
  if (disks.length === 0) {
    return (
      <Text type="supporting" color="secondary">
        {t('noDisks')}
      </Text>
    );
  }
  return (
    <VStack gap={3} width="100%">
      {disks.map((disk) => (
        <HostDiskItem key={disk.mountPoint + ':' + disk.name} disk={disk} locale={locale} />
      ))}
    </VStack>
  );
}
