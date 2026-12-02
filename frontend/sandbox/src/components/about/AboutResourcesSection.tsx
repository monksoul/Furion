'use client';

import { useTranslations } from 'next-intl';
import { ExternalLink } from 'lucide-react';
import { Divider } from '@astryxdesign/core/Divider';
import { HStack } from '@astryxdesign/core/HStack';
import { Heading } from '@astryxdesign/core/Heading';
import { Icon } from '@astryxdesign/core/Icon';
import { Link } from '@astryxdesign/core/Link';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { PageSection } from '@/components/common/PageSection';
import { DOCS_URL } from '@/lib/constants';

/** 文档链接，新标签打开 */
const DOCS_LINK = {
  href: DOCS_URL,
  target: '_blank',
  rel: 'noopener noreferrer'
} as const;

/** 文档与资源区块，显示文档链接、许可证和开源声明 */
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
        </HStack>
        <Divider />
        <VStack gap={1}>
          <Heading level={3}>{t('license')}</Heading>
          <Text type="supporting">{t('licenseValue')}</Text>
          <Text type="supporting" color="secondary">{t('licenseNote')}</Text>
        </VStack>
        <Text type="supporting" color="secondary">{t('openSource')}</Text>
      </VStack>
    </PageSection>
  );
}
