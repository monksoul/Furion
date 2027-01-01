'use client';

import { useTranslations } from 'next-intl';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Text } from '@astryxdesign/core/Text';
import { usePluginSlotLabel } from '@/hooks/use-enum-label';
import { PluginDetailCard } from '@/components/plugins/detail/PluginDetailCard';
import type { PluginDetail } from '@/lib/api/schemas';

/** 空值占位符 */
const EMPTY_TEXT = '—';

/** 部署属性 */
export interface PluginDeploymentCardProps {
  /** 插件部署块 */
  deployment: PluginDetail['deployment'];
}

/** 插件部署 */
export function PluginDeploymentCard({ deployment }: PluginDeploymentCardProps) {
  const t = useTranslations('plugins');
  const common = useTranslations('common');
  const slotLabel = usePluginSlotLabel();
  const shapeKey =
    deployment.shape === 'process'
      ? 'shapeProcess'
      : deployment.shape === 'frontend'
        ? 'shapeFrontend'
        : deployment.shape === 'inProcess'
          ? 'shapeInProcess'
          : 'shapeUnknown';
  const shapeText = t(shapeKey);

  return (
    <PluginDetailCard title={t('deployment')} description={t('deploymentDescription')}>
      <MetadataList columns={1} label={{ position: 'start' }}>
        <MetadataListItem label={t('shape')}>{shapeText}</MetadataListItem>
        <MetadataListItem label={t('slot')}>{slotLabel(deployment.slot)}</MetadataListItem>
        <MetadataListItem label={t('entry')}>
          <Text type="body" maxLines={1}>
            {deployment.entry === null || deployment.entry.length === 0 ? EMPTY_TEXT : deployment.entry}
          </Text>
        </MetadataListItem>
        <MetadataListItem label={t('homeDestination')}>
          <Text type="code" maxLines={1}>
            {deployment.home === null || deployment.home === undefined || deployment.home.length === 0
              ? EMPTY_TEXT
              : deployment.home}
          </Text>
        </MetadataListItem>
        <MetadataListItem label={t('targetFrameworks')}>
          {deployment.targetFrameworks.length > 0 ? deployment.targetFrameworks.join(', ') : EMPTY_TEXT}
        </MetadataListItem>
        <MetadataListItem label={t('sharedContracts')}>
          {deployment.sharedContracts.length > 0 ? deployment.sharedContracts.join(', ') : EMPTY_TEXT}
        </MetadataListItem>
        <MetadataListItem label={t('hostAssemblies')}>
          {deployment.hostAssemblies.length > 0 ? deployment.hostAssemblies.join(', ') : EMPTY_TEXT}
        </MetadataListItem>
        <MetadataListItem label={t('administrationContracts')}>
          {(deployment.administrationContracts?.length ?? 0) > 0
            ? deployment.administrationContracts?.join(', ')
            : EMPTY_TEXT}
        </MetadataListItem>
        <MetadataListItem label={t('hasFrontend')}>
          {deployment.hasFrontend ? common('yes') : common('no')}
        </MetadataListItem>
        <MetadataListItem label={t('hasProcess')}>
          {deployment.hasProcess ? common('yes') : common('no')}
        </MetadataListItem>
        <MetadataListItem label={t('system')}>{deployment.system ? common('yes') : common('no')}</MetadataListItem>
      </MetadataList>
    </PluginDetailCard>
  );
}
