'use client';

import type { ReactNode } from 'react';
import { useTranslations } from 'next-intl';
import { CheckCircle2 } from 'lucide-react';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Icon } from '@astryxdesign/core/Icon';
import { List, ListItem } from '@astryxdesign/core/List';
import { Text } from '@astryxdesign/core/Text';
import type { PendingCleanup } from '@/lib/api/schemas';
import { AttentionSectionCard, type AttentionSectionState } from '@/components/plugins/attention/AttentionSectionCard';

/** 待清理区块属性 */
export interface PendingCleanupSectionProps {
  /** 待清理查询状态 */
  state: AttentionSectionState<PendingCleanup>;
  /** 条目数量 */
  count: number;
  /** 区块头部的重启入口 */
  restartAction?: ReactNode;
}

/** 待清理区块 */
export function PendingCleanupSection({ state, count, restartAction }: PendingCleanupSectionProps) {
  const t = useTranslations('plugins.attention');
  const entries = state.data ?? [];

  return (
    <AttentionSectionCard
      title={t('pendingCleanup')}
      hint={t('pendingCleanupHint')}
      count={count}
      action={restartAction}
      state={state}
      empty={
        <EmptyState
          title={t('noPendingCleanup')}
          description={t('noPendingCleanupDescription')}
          icon={<Icon icon={CheckCircle2} size="lg" color="success" />}
          isCompact
        />
      }
    >
      <List hasDividers density="compact">
        {entries.map((entry) => (
          <ListItem
            key={entry.pluginId}
            label={
              <Text type="code" maxLines={1}>
                {entry.pluginId}
              </Text>
            }
            description={
              <Text type="supporting" color="secondary">
                {t('pendingCleanupItemHint')}
              </Text>
            }
          />
        ))}
      </List>
    </AttentionSectionCard>
  );
}
