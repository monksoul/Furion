'use client';

import { useTranslations } from 'next-intl';
import { Button } from '@astryxdesign/core/Button';
import { List, ListItem } from '@astryxdesign/core/List';
import { Text } from '@astryxdesign/core/Text';
import { healthDotTone } from '@/lib/status-tone';
import { useHealthLabel } from '@/hooks/use-health-label';
import type { PluginHealth } from '@/lib/api/schemas';
import { StatusLabel } from '@/components/common/StatusLabel';
import { AttentionSectionCard, type AttentionSectionState } from '@/components/plugins/attention/AttentionSectionCard';

/** 健康失败区块属性 */
export interface HealthFailuresSectionProps {
  /** 插件健康列表查询状态 */
  state: AttentionSectionState<PluginHealth>;
  /** 失败条目数量 */
  count: number;
  /** 打开插件健康详情对话框 */
  onOpenHealth: (pluginId: string) => void;
}

/** 健康失败区块 */
export function HealthFailuresSection({ state, count, onOpenHealth }: HealthFailuresSectionProps) {
  const t = useTranslations('plugins.attention');
  const healthLabel = useHealthLabel();
  const entries = [...(state.data ?? [])]
    .filter((entry) => entry.status !== 'healthy')
    .sort((left, right) => left.pluginId.localeCompare(right.pluginId));

  return (
    <AttentionSectionCard
      title={t('healthFailures')}
      hint={t('healthFailuresHint')}
      count={count}
      state={state}
      empty={
        <Text type="supporting" color="secondary">
          {t('noHealthFailures')}
        </Text>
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
            description={<StatusLabel label={healthLabel(entry.status)} tone={healthDotTone(entry.status)} />}
            endContent={
              <Button
                label={t('openHealthDetail')}
                variant="ghost"
                size="sm"
                onClick={() => onOpenHealth(entry.pluginId)}
              />
            }
          />
        ))}
      </List>
    </AttentionSectionCard>
  );
}
