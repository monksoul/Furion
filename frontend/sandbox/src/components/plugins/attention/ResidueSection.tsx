'use client';

import { useTranslations } from 'next-intl';
import { AlertTriangle } from 'lucide-react';
import { Button } from '@astryxdesign/core/Button';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { HStack } from '@astryxdesign/core/HStack';
import { Icon } from '@astryxdesign/core/Icon';
import { List, ListItem } from '@astryxdesign/core/List';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { residuePresentation } from '@/lib/attention-presentation';
import type { Residue } from '@/lib/api/schemas';
import { StatusLabel } from '@/components/common/StatusLabel';
import { AttentionSectionCard, type AttentionSectionState } from '@/components/plugins/attention/AttentionSectionCard';

/** 残留报告的风险排序 */
function residueOrder(status: string, staleBackup: boolean): number {
  const tone = residuePresentation(status, staleBackup).tone;
  if (tone === 'error') return 0;
  if (tone === 'warning') return 1;
  if (tone === 'neutral') return 2;
  return 3;
}

/** 残留区块属性 */
export interface ResidueSectionProps {
  /** 残留查询状态 */
  state: AttentionSectionState<Residue>;
  /** 报告条目数量 */
  count: number;
  /** 打开残留诊断对话框 */
  onOpenResidue: (pluginId: string) => void;
}

/** 残留区块 */
export function ResidueSection({ state, count, onOpenResidue }: ResidueSectionProps) {
  const t = useTranslations('plugins.attention');
  const attentionT = useTranslations('attention');
  const entries = [...(state.data ?? [])].sort((left, right) => {
    const order = residueOrder(left.status, left.staleBackup) - residueOrder(right.status, right.staleBackup);
    return order !== 0 ? order : left.pluginId.localeCompare(right.pluginId);
  });

  return (
    <AttentionSectionCard
      title={t('residue')}
      hint={t('residueScopeHint')}
      count={count}
      state={state}
      empty={
        <EmptyState
          title={t('noResidue')}
          description={t('noResidueScopeDescription')}
          icon={<Icon icon={AlertTriangle} size="lg" color="warning" />}
          isCompact
        />
      }
    >
      <VStack gap={2}>
        <List hasDividers density="compact">
          {entries.map((entry) => {
            const presentation = residuePresentation(entry.status, entry.staleBackup);
            const needsDiagnostics = entry.status !== 'clean' && entry.status !== 'no-load-context';
            const hasSeparateNextStep =
              presentation.nextStepKey !== 'nextResidueStaleBackup' &&
              presentation.nextStepKey !== 'nextResidueRestartPending';
            return (
              <ListItem
                key={entry.pluginId}
                label={
                  <HStack gap={2} vAlign="center" wrap="wrap">
                    <Text type="code" maxLines={1}>
                      {entry.pluginId}
                    </Text>
                    <StatusLabel label={t(presentation.labelKey)} tone={presentation.tone} />
                  </HStack>
                }
                description={
                  <VStack gap={1}>
                    <Text type="supporting" color="secondary">
                      {t(presentation.noteKey)}
                    </Text>
                    {hasSeparateNextStep ? (
                      <Text type="supporting" color="secondary">
                        {attentionT(presentation.nextStepKey)}
                      </Text>
                    ) : null}
                  </VStack>
                }
                endContent={
                  needsDiagnostics ? (
                    <Button
                      label={t('viewResidueDiagnostics')}
                      variant="ghost"
                      size="sm"
                      onClick={() => onOpenResidue(entry.pluginId)}
                    />
                  ) : null
                }
              />
            );
          })}
        </List>
        {entries.length > 0 ? (
          <Text type="supporting" color="secondary">
            {t('cleanReportScope')}
          </Text>
        ) : null}
      </VStack>
    </AttentionSectionCard>
  );
}
