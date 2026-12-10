'use client';

import { useTranslations } from 'next-intl';
import { Grid } from '@astryxdesign/core/Grid';
import { VStack } from '@astryxdesign/core/VStack';
import { useSession } from '@/stores/session';
import { PageLayout } from '@/components/common/PageLayout';
import { LiveClock } from '@/components/common/LiveClock';
import { AttentionQueue } from '@/components/overview/AttentionQueue';
import { OverviewHero } from '@/components/overview/OverviewHero';
import { HealthSnapshot } from '@/components/overview/HealthSnapshot';
import { RecentActivity } from '@/components/overview/RecentActivity';
import { QuickActions } from '@/components/overview/QuickActions';
import { useScheduledFullRefresh } from '@/components/shell/use-full-refresh';

/** 总览页属性 */
export interface OverviewViewProps {
  /** 当前语言 */
  locale: string;
}

/** 总览页 */
export function OverviewView({ locale }: OverviewViewProps) {
  const t = useTranslations('overview');
  const account = useSession((state) => state.account);
  const canPlugins = account?.capabilities.pluginsView === true;
  const canHealth = account?.capabilities.healthView === true;
  const canObserve = account?.capabilities.observabilityView === true;
  useScheduledFullRefresh();

  return (
    <PageLayout
      title={t('title')}
      description={t('subtitle')}
      actions={<LiveClock locale={locale} />}
      isContentScrollable
    >
      <VStack gap={0}>
        {canPlugins ? <OverviewHero locale={locale} /> : null}
        {canPlugins || canHealth ? <AttentionQueue locale={locale} /> : null}
        {canHealth ? <HealthSnapshot locale={locale} /> : null}
        <Grid columns={{ minWidth: 380, max: 2, repeat: 'fit' }} gap={0}>
          {canObserve ? <RecentActivity locale={locale} /> : null}
          <QuickActions locale={locale} />
        </Grid>
      </VStack>
    </PageLayout>
  );
}
