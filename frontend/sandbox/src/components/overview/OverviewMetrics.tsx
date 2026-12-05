'use client';

import { useTranslations } from 'next-intl';
import { Activity, AlertTriangle, Blocks, CircleSlash } from 'lucide-react';
import { Grid } from '@astryxdesign/core/Grid';
import { Icon } from '@astryxdesign/core/Icon';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { usePlugins } from '@/lib/api/hooks';
import { formatNumber } from '@/lib/format';
import { MetricTile } from '@/components/common/MetricTile';
import { AsyncSection } from '@/components/common/AsyncSection';
import { LoadingSection } from '@/components/common/LoadingSection';

/** 插件规模指标属性 */
export interface OverviewMetricsProps {
  /** 当前语言 */
  locale: string;
}

/** 插件规模指标带 */
export function OverviewMetrics({ locale }: OverviewMetricsProps) {
  const t = useTranslations('overview');
  const plugins = usePlugins();
  const rows = plugins.data?.items ?? [];
  const enabled = rows.filter((row) => row.state === 'enabled').length;
  const disabled = rows.filter((row) => row.state === 'disabled').length;
  const failed = rows.filter((row) => row.state === 'failed').length;

  return (
    <AsyncSection
      isLoading={plugins.isLoading}
      isValidating={plugins.isValidating}
      error={plugins.error}
      hasData={plugins.data !== undefined}
      isEmpty={rows.length === 0}
      onRetry={() => void plugins.mutate()}
      skeleton={<LoadingSection rows={2} compact />}
      empty={
        <EmptyState
          title={t('noPluginsInstalled')}
          description={t('noPluginsInstalledDescription')}
          icon={<Icon icon={Blocks} size="lg" color="secondary" />}
          isCompact
        />
      }
    >
      <Grid columns={{ minWidth: 150, max: 4, repeat: 'fit' }} gap={3}>
        <MetricTile
          label={t('pluginTotal')}
          value={formatNumber(rows.length, locale)}
          hint={t('pluginBreakdown', { enabled, disabled, failed })}
          icon={<Icon icon={Blocks} size="sm" color="secondary" />}
        />
        <MetricTile
          label={t('enabled')}
          value={formatNumber(enabled, locale)}
          hint={t('enabledHint')}
          icon={<Icon icon={Activity} size="sm" color={enabled > 0 ? 'success' : 'secondary'} />}
        />
        <MetricTile
          label={t('disabled')}
          value={formatNumber(disabled, locale)}
          hint={t('disabledHint')}
          icon={<Icon icon={CircleSlash} size="sm" color="secondary" />}
        />
        <MetricTile
          label={t('failed')}
          value={formatNumber(failed, locale)}
          hint={failed > 0 ? t('failedHint', { count: failed }) : t('noFailureHint')}
          icon={<Icon icon={AlertTriangle} size="sm" color={failed > 0 ? 'error' : 'secondary'} />}
        />
      </Grid>
    </AsyncSection>
  );
}
