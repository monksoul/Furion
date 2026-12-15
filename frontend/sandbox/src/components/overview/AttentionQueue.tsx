'use client';

import { useTranslations } from 'next-intl';
import { ArrowRight, ShieldCheck } from 'lucide-react';
import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { HStack } from '@astryxdesign/core/HStack';
import { Icon } from '@astryxdesign/core/Icon';
import { List } from '@astryxdesign/core/List';
import { Text } from '@astryxdesign/core/Text';
import { consoleHref } from '@/lib/api/base';
import { goToQueryUrl } from '@/lib/query';
import { useAdminBase } from '@/lib/location';
import { useSession } from '@/stores/session';
import { useAttention } from '@/hooks/use-attention';
import { useAttentionOverlays } from '@/hooks/use-attention-overlays';
import { ErrorState } from '@/components/common/ErrorState';
import { LoadingSection } from '@/components/common/LoadingSection';
import { PageSection } from '@/components/common/PageSection';
import { AttentionItemRow } from '@/components/overview/AttentionItemRow';

/** 待处理面板属性 */
export interface AttentionQueueProps {
  /** 当前语言 */
  locale: string;
}

/** 待处理事项面板 */
export function AttentionQueue({ locale }: AttentionQueueProps) {
  const t = useTranslations('overview');
  const attentionMsgT = useTranslations('attention');
  const attentionT = useTranslations('plugins.attention');
  const base = useAdminBase(locale);
  const account = useSession((state) => state.account);
  const canPlugins = account?.capabilities.pluginsView === true;
  const canHealth = account?.capabilities.healthView === true;
  const overlays = useAttentionOverlays(locale);
  const attention = useAttention({ plugins: canPlugins, health: canHealth });
  const summary = attention.summary;
  const hasError = attention.errors.length > 0;
  const isEmpty = !attention.isLoading && !hasError && summary.total === 0;
  const summaryItems = [
    {
      key: 'restarts',
      label: attentionT('pendingRestarts'),
      count: summary.pendingRestarts,
      variant: 'warning' as const,
    },
    { key: 'cleanup', label: attentionT('pendingCleanup'), count: summary.pendingCleanup, variant: 'neutral' as const },
    { key: 'blocked', label: attentionT('deadLetters'), count: summary.cleanupBlocked, variant: 'error' as const },
    { key: 'residue', label: attentionT('residue'), count: summary.residue, variant: 'warning' as const },
    ...(canHealth
      ? [
          {
            key: 'health',
            label: attentionMsgT('healthFailure'),
            count: summary.healthFailures,
            variant: 'error' as const,
          },
        ]
      : []),
  ];

  const emptyDescription =
    canPlugins && canHealth
      ? t('attentionEmptyDescription')
      : canHealth
        ? t('attentionEmptyLimitedDescription')
        : t('attentionEmptyPluginsOnlyDescription');

  return (
    <>
      <PageSection
        title={attentionT('title')}
        description={t('attentionDescription')}
        count={summary.total}
        action={
          canPlugins && summary.total > 0 ? (
            <Button
              label={t('viewAll')}
              variant="ghost"
              size="sm"
              endContent={<Icon icon={ArrowRight} size="sm" />}
              onClick={() => goToQueryUrl(consoleHref(base, locale, 'plugins?view=attention'))}
            />
          ) : undefined
        }
      >
        {canPlugins && summary.total > 0 ? (
          <HStack gap={2} vAlign="center" wrap="wrap">
            {summaryItems.map((item) => (
              <HStack key={item.key} gap={1} vAlign="center">
                <Text type="supporting" color="secondary">
                  {item.label}
                </Text>
                <Badge variant={item.count > 0 ? item.variant : 'neutral'} label={String(item.count)} />
              </HStack>
            ))}
          </HStack>
        ) : null}
        {hasError ? <ErrorState error={attention.errors[0]} onRetry={attention.retry} compact /> : null}
        {attention.isLoading ? <LoadingSection rows={3} compact /> : null}
        {isEmpty ? (
          <HStack gap={2} vAlign="center" wrap="wrap">
            <Icon icon={ShieldCheck} size="sm" color="success" />
            <Text type="body" weight="semibold">
              {attentionMsgT('empty')}
            </Text>
            <Text type="supporting" color="secondary">
              {emptyDescription}
            </Text>
            {canPlugins ? (
              <Text type="supporting" color="secondary">
                {t('attentionEmptyScope')}
              </Text>
            ) : null}
          </HStack>
        ) : null}
        {summary.total > 0 ? (
          <List hasDividers density="compact">
            {attention.items.slice(0, 6).map((item) => (
              <AttentionItemRow key={item.id} item={item} locale={locale} overlays={overlays} />
            ))}
          </List>
        ) : null}
      </PageSection>
      {overlays.overlays}
    </>
  );
}
