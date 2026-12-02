'use client';

import { useTranslations } from 'next-intl';
import { VStack } from '@astryxdesign/core/VStack';
import { PageLayout } from '@/components/common/PageLayout';
import { AboutProductSection } from '@/components/about/AboutProductSection';
import { AboutVersionsSection } from '@/components/about/AboutVersionsSection';
import { AboutResourcesSection } from '@/components/about/AboutResourcesSection';

/** 关于页，按产品、版本、资源依次排列 */
export function AboutView() {
  const t = useTranslations('about');

  return (
    <PageLayout title={t('title')} description={t('subtitle')}>
      <VStack gap={0}>
        <AboutProductSection />
        <AboutVersionsSection />
        <AboutResourcesSection />
      </VStack>
    </PageLayout>
  );
}
