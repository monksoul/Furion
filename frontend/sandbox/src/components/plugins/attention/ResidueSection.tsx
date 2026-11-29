'use client';

import { useTranslations } from 'next-intl';
import { CheckCircle2 } from 'lucide-react';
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

/** 残留区块属性。 */
export interface ResidueSectionProps {
  /** 残留查询状态。 */
  state: AttentionSectionState<Residue>;
  /** 报告条目数量，含 clean 行。 */
  count: number;
  /** 打开残留诊断对话框。 */
  onOpenResidue: (pluginId: string) => void;
}

/**
 * 卸载残留区块
 *
 * 按后端 status 分四种呈现：clean、no-load-context、restart-pending、leak-suspected，
 * 每行给一句“这意味着什么/不代表什么”。clean 只表示宿主报告已回收，未知状态会被
 * 折叠成 clean；空列表也不代表零残留。leak-suspected 与 restart-pending 可打开残留诊断。
 */
export function ResidueSection({ state, count, onOpenResidue }: ResidueSectionProps) {
  const t = useTranslations('plugins.attention');
  const entries = state.data ?? [];

  return (
    <AttentionSectionCard
      title={t('residue')}
      hint={t('residueScopeHint')}
      count={count}
      state={state}
      empty={<EmptyState title={t('noResidue')} description={t('noResidueScopeDescription')} icon={<Icon icon={CheckCircle2} size="lg" color="warning" />} isCompact />}
    >
      <VStack gap={2}>
        <List hasDividers density="compact">
          {entries.map((entry) => {
            const presentation = residuePresentation(entry.status, entry.staleBackup);
            const needsDiagnostics = !entry.staleBackup && (entry.status === 'leak-suspected' || entry.status === 'restart-pending');
            return (
              <ListItem
                key={entry.pluginId}
                label={
                  <HStack gap={2} vAlign="center" wrap="wrap">
                    <Text type="code" maxLines={1}>{entry.pluginId}</Text>
                    <StatusLabel label={t(presentation.labelKey)} tone={presentation.tone} />
                  </HStack>
                }
                description={<Text type="supporting" color="secondary">{t(presentation.noteKey)}</Text>}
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
        {entries.length > 0 ? <Text type="supporting" color="secondary">{t('cleanReportScope')}</Text> : null}
      </VStack>
    </AttentionSectionCard>
  );
}
