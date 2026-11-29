'use client';

import { useTranslations } from 'next-intl';
import { Grid } from '@astryxdesign/core/Grid';
import { VStack } from '@astryxdesign/core/VStack';
import { PageLayout } from '@/components/common/PageLayout';
import { AboutProductCard } from '@/components/about/AboutProductCard';
import { AboutVersionsCard } from '@/components/about/AboutVersionsCard';
import { AboutResourcesCard } from '@/components/about/AboutResourcesCard';

/**
 * 关于页
 *
 * 页头之后先给产品说明，再并列版本信息与文档资源。三块内容彼此独立：
 * 版本信息按 plugins.view 决定是否请求并独立呈现四态，其余两块是静态文案。
 */
export function AboutView() {
  const t = useTranslations('about');

  return (
    <PageLayout title={t('title')} description={t('subtitle')}>
      <VStack gap={5}>
        <AboutProductCard />
        <Grid columns={{ minWidth: 380, max: 2, repeat: 'fit' }} gap={5}>
          <AboutVersionsCard />
          <AboutResourcesCard />
        </Grid>
      </VStack>
    </PageLayout>
  );
}
