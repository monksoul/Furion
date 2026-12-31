'use client';

import { useTranslations } from 'next-intl';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { StatusLabel } from '@/components/common/StatusLabel';
import type { DotTone } from '@/lib/status-tone';
import type { FeedPackage } from '@/lib/api/schemas';

/** 源包状态属性 */
export interface FeedPackageStatusProps {
  /** 源里的插件包 */
  item: FeedPackage;
}

/** 源包安装状态 */
export function FeedPackageStatus({ item }: FeedPackageStatusProps) {
  const t = useTranslations('plugins.sources');
  const tone: DotTone = !item.installed ? 'neutral' : item.upgradeAvailable ? 'warning' : 'success';
  const label = !item.installed ? t('notInstalled') : item.upgradeAvailable ? t('upgradable') : t('installed');
  return (
    <VStack gap={0.5}>
      <StatusLabel label={label} tone={tone} />
      {item.installed && item.installedVersion !== null ? (
        <Text type="supporting" color="secondary">
          {t('installedVersionText', { version: item.installedVersion })}
        </Text>
      ) : null}
    </VStack>
  );
}
