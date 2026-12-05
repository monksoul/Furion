'use client';

import { useTranslations } from 'next-intl';
import { Heading } from '@astryxdesign/core/Heading';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { formatDateTime } from '@/lib/format';
import { PluginDetailCard } from '@/components/plugins/detail/PluginDetailCard';
import type { PluginDetail } from '@/lib/api/schemas';

/** 签名属性 */
export interface PluginSignatureCardProps {
  /** 包签名块 */
  signature: PluginDetail['signature'];
  /** 许可要求 */
  licensing: PluginDetail['licensing'];
  /** 当前语言 */
  locale: string;
}

/** 插件签名与许可 */
export function PluginSignatureCard({ signature, licensing, locale }: PluginSignatureCardProps) {
  const t = useTranslations('plugins');

  return (
    <PluginDetailCard title={t('signature')} description={t('signatureDescription')}>
      <VStack gap={3}>
        <MetadataList columns={1} label={{ position: 'start' }}>
          <MetadataListItem label={t('signatureStatus')}>
            {signature.signed ? t('signed') : t('unsigned')}
          </MetadataListItem>
          {signature.signer !== null && signature.signer.length > 0 ? (
            <MetadataListItem label={t('signer')}>
              <Text type="body" maxLines={1}>
                {signature.signer}
              </Text>
            </MetadataListItem>
          ) : null}
          {signature.fingerprint !== null ? (
            <MetadataListItem label={t('fingerprint')}>
              <Text type="code" maxLines={1}>
                {signature.fingerprint}
              </Text>
            </MetadataListItem>
          ) : null}
          {signature.signedAt !== null ? (
            <MetadataListItem label={t('signedAt')}>{formatDateTime(signature.signedAt, locale)}</MetadataListItem>
          ) : null}
        </MetadataList>
        <VStack gap={1}>
          <Heading level={3}>{t('licensing')}</Heading>
          <Text type="body">
            {licensing === null ? '—' : licensing.required ? t('licenseRequired') : t('licenseNotRequired')}
          </Text>
        </VStack>
      </VStack>
    </PluginDetailCard>
  );
}
