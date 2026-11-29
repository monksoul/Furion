'use client';

import { useTranslations } from 'next-intl';
import { ExternalLink } from 'lucide-react';
import { Card } from '@astryxdesign/core/Card';
import { Divider } from '@astryxdesign/core/Divider';
import { HStack } from '@astryxdesign/core/HStack';
import { Heading } from '@astryxdesign/core/Heading';
import { Icon } from '@astryxdesign/core/Icon';
import { Link } from '@astryxdesign/core/Link';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { DOCS_URL } from '@/lib/constants';

/** 外部文档链接：新标签打开并切断来源引用。 */
const DOCS_LINK = {
  href: DOCS_URL,
  target: '_blank',
  rel: 'noopener noreferrer'
} as const;

/**
 * 文档与资源卡
 *
 * 文档、许可证与开源声明都是随构建发布的静态文案，没有请求与四态。
 * 外部链接统一带 noopener noreferrer 在新标签打开，不展示内部路径。
 */
export function AboutResourcesCard() {
  const t = useTranslations('about');

  return (
    <Card padding={5}>
      <VStack gap={4}>
        <VStack gap={1}>
          <Heading level={2}>{t('resources')}</Heading>
          <Text type="supporting" color="secondary">{t('docsDescription')}</Text>
        </VStack>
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
          <Text type="supporting" weight="semibold">{t('license')}</Text>
          <Text type="supporting">{t('licenseValue')}</Text>
          <Text type="supporting" color="secondary">{t('licenseNote')}</Text>
        </VStack>
        <Text type="supporting" color="secondary">{t('openSource')}</Text>
      </VStack>
    </Card>
  );
}
