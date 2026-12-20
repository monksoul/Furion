'use client';

import { useTranslations } from 'next-intl';
import { Badge } from '@astryxdesign/core/Badge';
import { HStack } from '@astryxdesign/core/HStack';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { ExternalText } from '@/components/common/ExternalText';
import { PluginDetailCard } from '@/components/plugins/detail/PluginDetailCard';
import type { PluginDetail } from '@/lib/api/schemas';

/** 插件简介属性 */
export interface PluginAboutCardProps {
  /** 插件简介块 */
  about: PluginDetail['about'];
}

/** 插件简介 */
export function PluginAboutCard({ about }: PluginAboutCardProps) {
  const t = useTranslations('plugins');
  const tags = about.tags ?? [];

  return (
    <PluginDetailCard title={t('about')} description={t('aboutDescription')}>
      <VStack gap={3}>
        <Text type="body" maxLines={3} color={about.description === null ? 'secondary' : undefined}>
          {about.description ?? t('noDescription')}
        </Text>
        <MetadataList columns={1} label={{ position: 'start' }}>
          {tags.length > 0 ? (
            <MetadataListItem label={t('tags')}>
              <HStack gap={1} wrap="wrap">
                {tags.map((tag) => (
                  <Badge key={tag} variant="neutral" label={tag} />
                ))}
              </HStack>
            </MetadataListItem>
          ) : null}
          {about.author !== null && about.author.length > 0 ? (
            <MetadataListItem label={t('author')}>
              <Text type="body" maxLines={1}>
                {about.author}
              </Text>
            </MetadataListItem>
          ) : null}
          {about.company !== null && about.company.length > 0 ? (
            <MetadataListItem label={t('company')}>
              <Text type="body" maxLines={1}>
                {about.company}
              </Text>
            </MetadataListItem>
          ) : null}
          {about.license !== null && about.license.length > 0 ? (
            <MetadataListItem label={t('license')}>
              <Text type="body" maxLines={1}>
                {about.license}
              </Text>
            </MetadataListItem>
          ) : null}
          {about.targetFurionVersion !== null && about.targetFurionVersion.length > 0 ? (
            <MetadataListItem label={t('targetFurionVersion')}>
              <Text type="body" maxLines={1}>
                {about.targetFurionVersion}
              </Text>
            </MetadataListItem>
          ) : null}
          {about.repository !== null ? (
            <MetadataListItem label={t('repository')}>
              <ExternalText value={about.repository} />
            </MetadataListItem>
          ) : null}
          {about.homepage !== null ? (
            <MetadataListItem label={t('homepage')}>
              <ExternalText value={about.homepage} />
            </MetadataListItem>
          ) : null}
          {about.contactEmail !== null ? (
            <MetadataListItem label={t('contactEmail')}>
              <ExternalText value={about.contactEmail} />
            </MetadataListItem>
          ) : null}
          {about.contactUrl !== null ? (
            <MetadataListItem label={t('contactUrl')}>
              <ExternalText value={about.contactUrl} />
            </MetadataListItem>
          ) : null}
        </MetadataList>
      </VStack>
    </PluginDetailCard>
  );
}
