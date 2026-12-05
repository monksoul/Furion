'use client';

import { useTranslations } from 'next-intl';
import { Grid } from '@astryxdesign/core/Grid';
import { HStack } from '@astryxdesign/core/HStack';
import { VStack } from '@astryxdesign/core/VStack';
import { PageLayout } from '@/components/common/PageLayout';
import { BaiqianSupport } from '@/components/common/BaiqianSupport';
import { AboutProductSection } from '@/components/about/AboutProductSection';
import { AboutVersionsSection } from '@/components/about/AboutVersionsSection';
import { AboutResourcesSection } from '@/components/about/AboutResourcesSection';

/** 关于页 */
export function AboutView() {
  const t = useTranslations('about');

  return (
    <PageLayout title={t('title')} description={t('subtitle')}>
      <VStack gap={0} width="100%">
        <AboutProductSection />
        <Grid columns={{ minWidth: 380, max: 2, repeat: 'fit' }} gap={0} align="start">
          <AboutVersionsSection />
          <AboutResourcesSection />
        </Grid>
        <HStack justify="center" width="100%" paddingBlock={4}>
          <BaiqianSupport />
        </HStack>
      </VStack>
    </PageLayout>
  );
}
