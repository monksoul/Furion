'use client';

import { useTranslations } from 'next-intl';
import { Grid } from '@astryxdesign/core/Grid';
import { VStack } from '@astryxdesign/core/VStack';
import { useSession } from '@/stores/session';
import { PageLayout } from '@/components/common/PageLayout';
import { AttentionQueue } from '@/components/overview/AttentionQueue';
import { OverviewHero } from '@/components/overview/OverviewHero';
import { HealthSnapshot } from '@/components/overview/HealthSnapshot';
import { RecentActivity } from '@/components/overview/RecentActivity';
import { QuickActions } from '@/components/overview/QuickActions';

/** 总览页属性。 */
export interface OverviewViewProps {
  /** 当前语言。 */
  locale: string;
}

/**
 * 运维者首页
 *
 * 信息顺序固定为：系统状态（宿主身份与插件规模）、待处理事项、健康状况、
 * 最近活动、快捷操作。先给上下文再给行动项；每个区块自己取数、自己处理
 * 加载/空/错误，单个区块失败不影响其它区块。
 */
export function OverviewView({ locale }: OverviewViewProps) {
  const t = useTranslations('overview');
  const account = useSession((state) => state.account);
  const canPlugins = account?.capabilities.pluginsView === true;
  const canHealth = account?.capabilities.healthView === true;
  const canObserve = account?.capabilities.observabilityView === true;

  return (
    <PageLayout title={t('title')} description={t('subtitle')}>
      <VStack gap={5}>
        {canPlugins ? <OverviewHero locale={locale} /> : null}
        {canPlugins || canHealth ? <AttentionQueue locale={locale} /> : null}
        {canHealth ? <HealthSnapshot locale={locale} /> : null}
        <Grid columns={{ minWidth: 380, max: 2, repeat: 'fit' }} gap={5}>
          {canObserve ? <RecentActivity locale={locale} /> : null}
          <QuickActions locale={locale} />
        </Grid>
      </VStack>
    </PageLayout>
  );
}
