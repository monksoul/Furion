'use client';

import { useTranslations } from 'next-intl';
import { ArrowRight, ShieldCheck } from 'lucide-react';
import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { Card } from '@astryxdesign/core/Card';
import { HStack } from '@astryxdesign/core/HStack';
import { Heading } from '@astryxdesign/core/Heading';
import { Icon } from '@astryxdesign/core/Icon';
import { List } from '@astryxdesign/core/List';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { consoleHref } from '@/lib/api/base';
import { goToQueryUrl } from '@/lib/query';
import { useAdminBase } from '@/lib/location';
import { useSession } from '@/stores/session';
import { useAttention } from '@/hooks/use-attention';
import { useAttentionOverlays } from '@/hooks/use-attention-overlays';
import { ErrorState } from '@/components/common/ErrorState';
import { LoadingSection } from '@/components/common/LoadingSection';
import { AttentionItemRow } from '@/components/overview/AttentionItemRow';

/** 待处理面板属性。 */
export interface AttentionQueueProps {
  /** 当前语言。 */
  locale: string;
}

/**
 * 待处理事项
 *
 * 按固定严重度排序：清理已放弃 > 泄漏疑似 > 待重启 > 待清理 > 健康失败。
 * 每行给出下一步与唯一的直达动作；加载、空态与失败分别呈现，失败时不会显示成空队列。
 */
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

  const emptyDescription = canPlugins && canHealth
    ? t('attentionEmptyDescription')
    : canHealth
      ? t('attentionEmptyLimitedDescription')
      : t('attentionEmptyPluginsOnlyDescription');

  return (
    <>
      <Card padding={5}>
        <VStack gap={3}>
          <HStack gap={3} justify="between" vAlign="start" wrap="wrap">
            <VStack gap={1}>
              <HStack gap={2} vAlign="center" wrap="wrap">
                <Heading level={2}>{attentionT('title')}</Heading>
                <Badge variant={summary.total > 0 ? 'warning' : 'success'} label={String(summary.total)} />
              </HStack>
              <Text type="supporting" color="secondary">{t('attentionDescription')}</Text>
              {canPlugins ? (
                <Text type="supporting" color="secondary" hasTabularNumbers>
                  {t(canHealth ? 'attentionHintFull' : 'attentionHint', {
                    restarts: summary.pendingRestarts,
                    cleanup: summary.pendingCleanup,
                    blocked: summary.cleanupBlocked,
                    residue: summary.residue,
                    health: summary.healthFailures
                  })}
                </Text>
              ) : null}
            </VStack>
            {canPlugins && summary.total > 0 ? (
              <Button
                label={t('viewAll')}
                variant="ghost"
                size="sm"
                endContent={<Icon icon={ArrowRight} size="sm" />}
                onClick={() => goToQueryUrl(consoleHref(base, locale, 'plugins?view=attention'))}
              />
            ) : null}
          </HStack>
          {hasError ? <ErrorState error={attention.errors[0]} onRetry={attention.retry} compact /> : null}
          {attention.isLoading ? <LoadingSection rows={3} compact /> : null}
          {isEmpty ? (
            <HStack gap={2} vAlign="center" wrap="wrap">
              <Icon icon={ShieldCheck} size="sm" color="success" />
              <Text type="body" weight="semibold">{attentionMsgT('empty')}</Text>
              <Text type="supporting" color="secondary">{emptyDescription}</Text>
              {canPlugins ? <Text type="supporting" color="secondary">{t('attentionEmptyScope')}</Text> : null}
            </HStack>
          ) : null}
          {summary.total > 0 ? (
            <List hasDividers density="compact">
              {attention.items.slice(0, 6).map((item) => (
                <AttentionItemRow key={item.id} item={item} locale={locale} overlays={overlays} />
              ))}
            </List>
          ) : null}
        </VStack>
      </Card>
      {overlays.overlays}
    </>
  );
}
