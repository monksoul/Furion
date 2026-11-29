'use client';

import { useTranslations } from 'next-intl';
import { Divider } from '@astryxdesign/core/Divider';
import { HStack } from '@astryxdesign/core/HStack';
import { Icon } from '@astryxdesign/core/Icon';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { BrandMark } from '@/components/common/BrandMark';

/** 核心能力列表：三项控制台主能力，使用同一图标与层级。 */
const FEATURES = ['auth.panelFeaturePlugins', 'auth.panelFeatureAttention', 'auth.panelFeatureObserve'] as const;

/**
 * 登录页品牌面板
 *
 * 宽屏双栏布局的左侧区域；没有请求与四态，全部是静态产品说明。
 * 面板内不出现 h1，页面唯一标题由登录卡承担。
 */
export function LoginBrandPanel() {
  const t = useTranslations();

  return (
    <VStack gap={6} height="100%" justify="between">
      <VStack gap={6}>
        <HStack gap={3} vAlign="center">
          <BrandMark size={48} />
          <VStack gap={0.5}>
            <Text type="large" weight="bold">{t('app.name')}</Text>
            <Text type="supporting">{t('app.tagline')}</Text>
          </VStack>
        </HStack>
        <VStack gap={2} maxWidth={460}>
          <Text type="supporting">{t('auth.panelQuoteLabel')}</Text>
          <VStack gap={0}>
            <Text type="display-3">{t('auth.panelQuoteLine1')}</Text>
            <Text type="display-3">{t('auth.panelQuoteLine2')}</Text>
          </VStack>
        </VStack>
        <Divider />
        <VStack gap={2}>
          <Text type="label" weight="semibold">{t('auth.panelFeaturesTitle')}</Text>
          {FEATURES.map((feature) => (
            <HStack key={feature} gap={2} vAlign="center">
              <Icon icon="check" size="sm" color="secondary" />
              <Text>{t(feature)}</Text>
            </HStack>
          ))}
        </VStack>
      </VStack>
      <Text type="supporting">{t('auth.panelFooter')}</Text>
    </VStack>
  );
}
