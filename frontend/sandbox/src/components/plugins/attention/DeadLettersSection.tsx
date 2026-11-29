'use client';

import { useTranslations } from 'next-intl';
import { ArrowRight, CheckCircle2 } from 'lucide-react';
import { Button } from '@astryxdesign/core/Button';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Icon } from '@astryxdesign/core/Icon';
import { List, ListItem } from '@astryxdesign/core/List';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { consoleHref } from '@/lib/api/base';
import { goToQueryUrl } from '@/lib/query';
import { useAdminBase } from '@/lib/location';
import type { CleanupDeadLetter } from '@/lib/api/schemas';
import { AttentionSectionCard, type AttentionSectionState } from '@/components/plugins/attention/AttentionSectionCard';

/** 死信区块属性。 */
export interface DeadLettersSectionProps {
  /** 死信查询状态；403 显示错误态，404 由父级隐藏整块。 */
  state: AttentionSectionState<CleanupDeadLetter>;
  /** 条目数量。 */
  count: number;
  /** 当前语言。 */
  locale: string;
}

/**
 * 清理已放弃的残留区块
 *
 * 自动清理重试到上限后停止，只留下失败次数；这些条目需要人工检查安装目录与
 * 数据目录，或重装同名插件复位。每行提供进入插件详情的诊断入口。
 */
export function DeadLettersSection({ state, count, locale }: DeadLettersSectionProps) {
  const t = useTranslations('plugins.attention');
  const base = useAdminBase(locale);
  const entries = state.data ?? [];

  return (
    <AttentionSectionCard
      title={t('deadLetters')}
      hint={t('deadLettersDescription')}
      count={count}
      state={state}
      empty={<EmptyState title={t('noDeadLetters')} description={t('noDeadLettersDescription')} icon={<Icon icon={CheckCircle2} size="lg" color="success" />} isCompact />}
    >
      <List hasDividers density="compact">
        {entries.map((entry) => (
          <ListItem
            key={entry.pluginId}
            label={<Text type="code" maxLines={1}>{entry.pluginId}</Text>}
            description={
              <VStack as="span" gap={1}>
                <Text type="supporting" hasTabularNumbers>{t('deadLetterAttemptsValue', { count: entry.attempts })}</Text>
                <Text type="supporting" color="secondary">{t('cleanupBlockedHint')}</Text>
              </VStack>
            }
            endContent={
              <Button
                label={t('deadLetterDiagnostics')}
                variant="ghost"
                size="sm"
                endContent={<Icon icon={ArrowRight} size="sm" />}
                onClick={() => goToQueryUrl(consoleHref(base, locale, 'plugins?view=detail&id=' + encodeURIComponent(entry.pluginId)))}
              />
            }
          />
        ))}
      </List>
    </AttentionSectionCard>
  );
}
