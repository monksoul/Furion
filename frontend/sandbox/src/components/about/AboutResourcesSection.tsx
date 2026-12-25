'use client';

import { useTranslations } from 'next-intl';
import { ExternalLink } from 'lucide-react';
import { HStack } from '@astryxdesign/core/HStack';
import { Heading } from '@astryxdesign/core/Heading';
import { Icon } from '@astryxdesign/core/Icon';
import { Link } from '@astryxdesign/core/Link';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { PageSection } from '@/components/common/PageSection';
import { DOCS_URL, MARKETPLACE_URL } from '@/lib/constants';

/** 文档链接 */
const DOCS_LINK = {
  href: DOCS_URL,
  target: '_blank',
  rel: 'noopener noreferrer',
} as const;

/** 插件市场链接 */
const MARKETPLACE_LINK = {
  href: MARKETPLACE_URL,
  target: '_blank',
  rel: 'noopener noreferrer',
} as const;

/** 文档与资源区块 */
export function AboutResourcesSection() {
  const t = useTranslations('about');

  return (
    <PageSection title={t('resources')} description={t('docsDescription')}>
      <VStack gap={4}>
        <HStack gap={2} vAlign="center" wrap="wrap">
          <Link {...DOCS_LINK} type="body" isStandalone>
            <HStack as="span" gap={1} vAlign="center">
              <Text type="body">{t('docs')}</Text>
              <Icon icon={ExternalLink} size="sm" />
            </HStack>
          </Link>
          <Link {...MARKETPLACE_LINK} type="body" isStandalone>
            <HStack as="span" gap={1} vAlign="center">
              <Text type="body">{t('marketplace')}</Text>
              <Icon icon={ExternalLink} size="sm" />
            </HStack>
          </Link>
        </HStack>
        <VStack gap={1}>
          <Heading level={3}>{t('license')}</Heading>
          <Text type="supporting">{t('licenseValue')}</Text>
          <Text type="supporting" color="secondary">
            {t('licenseNote')}
          </Text>
        </VStack>
        <Text type="supporting" color="secondary">
          {t('openSource')}
        </Text>
      </VStack>
    </PageSection>
  );
}
