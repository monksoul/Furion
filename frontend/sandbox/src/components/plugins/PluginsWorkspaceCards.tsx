'use client';

import { useTranslations } from 'next-intl';
import {
  Activity,
  AlertTriangle,
  ArrowRight,
  BadgeCheck,
  Ban,
  Blocks,
  Download,
  PackageX,
  RotateCcw,
  Trash2,
} from 'lucide-react';
import type { SWRResponse } from 'swr';
import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Grid } from '@astryxdesign/core/Grid';
import { Icon } from '@astryxdesign/core/Icon';
import { List, ListItem } from '@astryxdesign/core/List';
import type { ApiError } from '@/lib/errors';
import { consoleHref } from '@/lib/api/base';
import type { PluginList, PluginRow } from '@/lib/api/schemas';
import { goToQueryUrl } from '@/lib/query';
import { useAdminBase } from '@/lib/location';
import type { useAttention } from '@/hooks/use-attention';
import { useSession } from '@/stores/session';
import { MetricTile } from '@/components/common/MetricTile';
import { AsyncSection } from '@/components/common/AsyncSection';
import { ErrorState } from '@/components/common/ErrorState';
import { LoadingSection } from '@/components/common/LoadingSection';
import { PageSection } from '@/components/common/PageSection';

/** 插件计数属性 */
export interface PluginCountsCardProps {
  /** 插件列表查询结果 */
  plugins: SWRResponse<PluginList, ApiError>;
  /** 插件行数据 */
  rows: PluginRow[];
}

/** 插件计数 */
export function PluginCountsCard({ plugins, rows }: PluginCountsCardProps) {
  const t = useTranslations('plugins');
  const overviewT = useTranslations('overview');
  const enabled = rows.filter((row) => row.state === 'enabled').length;
  const disabled = rows.filter((row) => row.state === 'disabled').length;
  const failed = rows.filter((row) => row.state === 'failed').length;
  return (
    <PageSection title={t('workspace.title')} description={t('workspace.description')}>
      <AsyncSection
        isLoading={plugins.isLoading}
        isValidating={plugins.isValidating}
        error={plugins.error}
        hasData={plugins.data !== undefined}
        onRetry={() => void plugins.mutate()}
        skeleton={<LoadingSection rows={2} compact />}
      >
        <Grid columns={{ minWidth: 150, max: 4, repeat: 'fit' }} gap={3}>
          <MetricTile
            label={overviewT('pluginTotal')}
            value={rows.length}
            hint={t('workspace.totalHint')}
            icon={<Icon icon={Blocks} size="sm" color="secondary" />}
          />
          <MetricTile
            label={overviewT('enabled')}
            value={enabled}
            hint={overviewT('pluginBreakdown', { enabled, disabled, failed })}
            icon={<Icon icon={Activity} size="sm" color={enabled > 0 ? 'success' : 'secondary'} />}
          />
          <MetricTile
            label={overviewT('disabled')}
            value={disabled}
            hint={t('workspace.disabledHint')}
            icon={<Icon icon={Ban} size="sm" color="secondary" />}
          />
          <MetricTile
            label={t('workspace.failed')}
            value={failed}
            hint={t('workspace.failedHint')}
            icon={<Icon icon={AlertTriangle} size="sm" color={failed > 0 ? 'warning' : 'secondary'} />}
          />
        </Grid>
      </AsyncSection>
    </PageSection>
  );
}

/** 待处理属性 */
export interface PluginAttentionCardProps {
  /** 待处理聚合结果 */
  attention: ReturnType<typeof useAttention>;
  /** 当前语言 */
  locale: string;
}

/** 待处理 */
export function PluginAttentionCard({ attention, locale }: PluginAttentionCardProps) {
  const t = useTranslations('plugins');
  const attentionT = useTranslations('plugins.attention');
  const base = useAdminBase(locale);
  const account = useSession((state) => state.account);
  const canHealth = account?.capabilities.healthView === true;
  const countOf = (kind: string): number => attention.items.filter((item) => item.kind === kind).length;
  const healthCount = countOf('health');
  const restartCount = countOf('pending-restart');
  const cleanupCount = countOf('pending-cleanup');
  const deadLetterCount = countOf('cleanup-blocked');
  const residueCount = countOf('residue');
  const attentionCount = attention.count;
  const ledgersReady = !attention.isLoading;
  const error = attention.errors[0];
  const retry = (): void => attention.retry();
  const goAttention = (): void => {
    goToQueryUrl(consoleHref(base, locale, 'plugins?view=attention'));
  };
  return (
    <PageSection
      title={attentionT('title')}
      description={t('workspace.attentionDescription')}
      count={ledgersReady ? attentionCount : undefined}
      action={
        <Button
          label={attentionT('viewPending')}
          variant="ghost"
          size="sm"
          endContent={<Icon icon={ArrowRight} size="sm" />}
          onClick={goAttention}
        />
      }
    >
      {error !== undefined ? <ErrorState error={error} onRetry={retry} compact /> : null}
      {!ledgersReady && error === undefined ? <LoadingSection rows={3} compact /> : null}
      {ledgersReady && error === undefined && attentionCount === 0 ? (
        <EmptyState
          title={t('workspace.allClear')}
          description={t('workspace.allClearDescription')}
          icon={<Icon icon={BadgeCheck} size="lg" color="success" />}
          isCompact
        />
      ) : null}
      {error === undefined && attentionCount > 0 ? (
        <List hasDividers density="compact">
          {canHealth ? (
            <ListItem
              label={t('workspace.health')}
              description={t('workspace.healthDescription')}
              startContent={<Icon icon={AlertTriangle} size="sm" color={healthCount > 0 ? 'error' : 'secondary'} />}
              endContent={<Badge variant={healthCount > 0 ? 'warning' : 'neutral'} label={String(healthCount)} />}
              onClick={goAttention}
            />
          ) : null}
          <ListItem
            label={t('workspace.restarts')}
            description={attentionT('pendingRestartsHint')}
            startContent={<Icon icon={RotateCcw} size="sm" color="warning" />}
            endContent={<Badge variant={restartCount > 0 ? 'warning' : 'neutral'} label={String(restartCount)} />}
            onClick={goAttention}
          />
          <ListItem
            label={attentionT('pendingCleanup')}
            description={t('workspace.cleanupDescription')}
            startContent={<Icon icon={Trash2} size="sm" color="secondary" />}
            endContent={<Badge variant={cleanupCount > 0 ? 'warning' : 'neutral'} label={String(cleanupCount)} />}
            onClick={goAttention}
          />
          <ListItem
            label={t('workspace.deadLetters')}
            description={attentionT('deadLettersDescription')}
            startContent={<Icon icon={PackageX} size="sm" color={deadLetterCount > 0 ? 'error' : 'secondary'} />}
            endContent={<Badge variant={deadLetterCount > 0 ? 'warning' : 'neutral'} label={String(deadLetterCount)} />}
            onClick={goAttention}
          />
          <ListItem
            label={attentionT('residue')}
            description={t('workspace.residueDescription')}
            startContent={<Icon icon={AlertTriangle} size="sm" color={residueCount > 0 ? 'warning' : 'secondary'} />}
            endContent={<Badge variant={residueCount > 0 ? 'warning' : 'neutral'} label={String(residueCount)} />}
            onClick={goAttention}
          />
        </List>
      ) : null}
    </PageSection>
  );
}

/** 快捷入口属性 */
export interface PluginQuickActionsCardProps {
  /** 当前语言 */
  locale: string;
}

/** 快捷入口 */
export function PluginQuickActionsCard({ locale }: PluginQuickActionsCardProps) {
  const t = useTranslations('plugins');
  const base = useAdminBase(locale);
  const account = useSession((state) => state.account);
  const canInstall = account?.capabilities.pluginsInstall === true;
  const canView = account?.capabilities.pluginsView === true;
  const canObserve = account?.capabilities.observabilityView === true;
  return (
    <PageSection title={t('workspace.quickTitle')}>
      <List hasDividers density="compact">
        {canInstall ? (
          <ListItem
            label={t('install')}
            description={t('installDescription')}
            startContent={<Icon icon={Download} size="sm" color="accent" />}
            endContent={<Icon icon={ArrowRight} size="sm" color="secondary" />}
            onClick={() => goToQueryUrl(consoleHref(base, locale, 'plugins?view=install'))}
          />
        ) : null}
        {canView ? (
          <ListItem
            label={t('trustedAuthors')}
            description={t('trust.description')}
            startContent={<Icon icon={BadgeCheck} size="sm" color="secondary" />}
            endContent={<Icon icon={ArrowRight} size="sm" color="secondary" />}
            onClick={() => goToQueryUrl(consoleHref(base, locale, 'plugins?view=trusted-authors'))}
          />
        ) : null}
        {canObserve ? (
          <ListItem
            label={t('workspace.openObserve')}
            description={t('workspace.openObserveDescription')}
            startContent={<Icon icon={ArrowRight} size="sm" color="secondary" />}
            endContent={<Icon icon={ArrowRight} size="sm" color="secondary" />}
            onClick={() => goToQueryUrl(consoleHref(base, locale, 'observe?view=events'))}
          />
        ) : null}
      </List>
    </PageSection>
  );
}
