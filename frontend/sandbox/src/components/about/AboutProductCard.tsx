'use client';

import { useTranslations } from 'next-intl';
import { Card } from '@astryxdesign/core/Card';
import { HStack } from '@astryxdesign/core/HStack';
import { Heading } from '@astryxdesign/core/Heading';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { BrandMark } from '@/components/common/BrandMark';

/**
 * 产品说明卡
 *
 * 只呈现产品名、一句话定位与品牌标识，没有请求与四态；版本信息在独立卡片中。
 */
export function AboutProductCard() {
  const t = useTranslations('about');
  const app = useTranslations('app');

  return (
    <Card padding={5}>
      <HStack gap={4} vAlign="center" wrap="wrap">
        <BrandMark size={40} />
        <VStack gap={1}>
          <Heading level={2}>{app('name')}</Heading>
          <Text type="supporting" color="secondary">{t('productDescription')}</Text>
        </VStack>
      </HStack>
    </Card>
  );
}
