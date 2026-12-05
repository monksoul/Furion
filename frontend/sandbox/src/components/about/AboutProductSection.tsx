'use client';

import { useTranslations } from 'next-intl';
import { Text } from '@astryxdesign/core/Text';
import { PageSection } from '@/components/common/PageSection';

/** 产品信息区块 */
export function AboutProductSection() {
  const t = useTranslations('about');
  const app = useTranslations('app');

  return (
    <PageSection title={app('name')}>
      <Text type="supporting" color="secondary">
        {t('productDescription')}
      </Text>
    </PageSection>
  );
}
