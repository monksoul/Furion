'use client';

import { useTranslations } from 'next-intl';
import { Activity, AlertTriangle, Blocks, CircleSlash } from 'lucide-react';
import { Grid } from '@astryxdesign/core/Grid';
import { Icon } from '@astryxdesign/core/Icon';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { usePlugins } from '@/lib/api/hooks';
import { consoleHref } from '@/lib/api/base';
import { formatNumber } from '@/lib/format';
import { useAdminBase } from '@/lib/location';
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
  const base = useAdminBase(locale);
  const plugins = usePlugins();
  const rows = plugins.data?.items ?? [];
  const pluginsHref = consoleHref(base, locale, 'plugins');
  const stateHref = (state: string): string => consoleHref(base, locale, 'plugins?state=' + state);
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
          hint={t('pluginTotalHint')}
          icon={<Icon icon={Blocks} size="sm" color="secondary" />}
          href={pluginsHref}
        />
        <MetricTile
          label={t('enabled')}
          value={formatNumber(enabled, locale)}
          hint={t('enabledHint')}
          icon={<Icon icon={Activity} size="sm" color={enabled > 0 ? 'success' : 'secondary'} />}
          href={stateHref('enabled')}
        />
        <MetricTile
          label={t('disabled')}
          value={formatNumber(disabled, locale)}
          hint={t('disabledHint')}
          icon={<Icon icon={CircleSlash} size="sm" color="secondary" />}
          href={stateHref('disabled')}
        />
        <MetricTile
          label={t('failed')}
          value={formatNumber(failed, locale)}
          hint={failed > 0 ? t('failedHint', { count: failed }) : t('noFailureHint')}
          icon={<Icon icon={AlertTriangle} size="sm" color={failed > 0 ? 'error' : 'secondary'} />}
          href={stateHref('failed')}
        />
      </Grid>
    </AsyncSection>
  );
}
