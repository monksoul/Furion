'use client';

import type { ReactNode } from 'react';
import { useTranslations } from 'next-intl';
import { CheckCircle2 } from 'lucide-react';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Icon } from '@astryxdesign/core/Icon';
import { List, ListItem } from '@astryxdesign/core/List';
import { Text } from '@astryxdesign/core/Text';
import { Token } from '@astryxdesign/core/Token';
import { VStack } from '@astryxdesign/core/VStack';
import { attentionPresentation } from '@/lib/attention-presentation';
import type { PendingRestart } from '@/lib/api/schemas';
import { AttentionSectionCard, type AttentionSectionState } from '@/components/plugins/attention/AttentionSectionCard';

/** 待重启区块属性 */
export interface PendingRestartsSectionProps {
  /** 待重启查询状态 */
  state: AttentionSectionState<PendingRestart>;
  /** 条目数量 */
  count: number;
  /** 区块头部的重启入口 */
  restartAction?: ReactNode;
}

/** 待重启区块 */
export function PendingRestartsSection({ state, count, restartAction }: PendingRestartsSectionProps) {
  const t = useTranslations('plugins.attention');
  const attentionT = useTranslations('attention');
  const entries = state.data ?? [];

  return (
    <AttentionSectionCard
      title={t('pendingRestarts')}
      hint={t('pendingRestartsHint')}
      count={count}
      action={restartAction}
      state={state}
      empty={
        <EmptyState
          title={t('noPendingRestarts')}
          description={t('noPendingRestartsDescription')}
          icon={<Icon icon={CheckCircle2} size="lg" color="success" />}
          isCompact
        />
      }
    >
      <List hasDividers density="compact">
        {entries.map((entry) => {
          const presentation = attentionPresentation('pending-restart', entry.reason, entry.reason);
          return (
            <ListItem
              key={entry.pluginId}
              label={
                <Text type="code" maxLines={1}>
                  {entry.pluginId}
                </Text>
              }
              description={
                <VStack as="span" gap={1}>
                  <Text type="supporting">{t(presentation.statusKey ?? 'reasonUnknown')}</Text>
                  <Text type="supporting" color="secondary">
                    {attentionT(presentation.nextStepKey)}
                  </Text>
                </VStack>
              }
              endContent={<Token size="sm" label={entry.version} />}
            />
          );
        })}
      </List>
    </AttentionSectionCard>
  );
}
