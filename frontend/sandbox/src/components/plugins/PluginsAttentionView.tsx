'use client';

import type { SWRResponse } from 'swr';
import { useTranslations } from 'next-intl';
import { CheckCircle2, RotateCcw } from 'lucide-react';
import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { HStack } from '@astryxdesign/core/HStack';
import { Icon } from '@astryxdesign/core/Icon';
import { Section } from '@astryxdesign/core/Section';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import {
  isCleanupDeadLettersUnavailable,
  useCleanupDeadLetters,
  usePendingCleanup,
  usePendingRestarts,
  useResidue,
} from '@/lib/api/hooks';
import type { ApiError } from '@/lib/errors';
import { buildAttentionItems, isLedgerAttentionClear, summarizeAttention } from '@/lib/attention-summary';
import { useAttentionOverlays } from '@/hooks/use-attention-overlays';
import { PendingRestartsSection } from '@/components/plugins/attention/PendingRestartsSection';
import { PendingCleanupSection } from '@/components/plugins/attention/PendingCleanupSection';
import { DeadLettersSection } from '@/components/plugins/attention/DeadLettersSection';
import { ResidueSection } from '@/components/plugins/attention/ResidueSection';
import type { AttentionSectionState } from '@/components/plugins/attention/AttentionSectionCard';

/** 插件待处理视图属性 */
interface PluginsAttentionViewProps {
  /** 当前语言 */
  locale: string;
}

/** 把查询状态转成区块入参 */
function sectionState<T>(query: SWRResponse<T[], ApiError>): AttentionSectionState<T> {
  return {
    data: query.data,
    isLoading: query.isLoading,
    isValidating: query.isValidating,
    error: query.error,
    onRetry: () => void query.mutate(),
  };
}

/** 插件待处理视图 */
export function PluginsAttentionView({ locale }: PluginsAttentionViewProps) {
  const t = useTranslations('plugins.attention');
  const restarts = usePendingRestarts();
  const cleanup = usePendingCleanup();
  const deadLetters = useCleanupDeadLetters();
  const residue = useResidue();
  const overlays = useAttentionOverlays(locale);
  const restartsData = restarts.data ?? [];
  const cleanupData = cleanup.data ?? [];
  const deadLettersData = deadLetters.data ?? [];
  const residueEntries = residue.data ?? [];
  const deadLettersUnavailable = isCleanupDeadLettersUnavailable(deadLetters.error);
  const summary = summarizeAttention(
    buildAttentionItems({
      restarts: restartsData,
      cleanup: cleanupData,
      deadLetters: deadLettersData,
      residue: residueEntries,
    }),
  );
  const deadLettersReady = deadLetters.data !== undefined || deadLettersUnavailable;
  const queriesReady =
    restarts.data !== undefined && cleanup.data !== undefined && residue.data !== undefined && deadLettersReady;
  const queriesFailed =
    restarts.error !== undefined ||
    cleanup.error !== undefined ||
    residue.error !== undefined ||
    (deadLetters.error !== undefined && !deadLettersUnavailable);
  const allClean =
    queriesReady &&
    !queriesFailed &&
    isLedgerAttentionClear({
      restarts: restartsData,
      cleanup: cleanupData,
      deadLetters: deadLettersData,
      residue: residueEntries,
    });
  const showTotal = queriesReady && !queriesFailed;
  const restartNowAction =
    overlays.canRestart && (summary.pendingRestarts > 0 || summary.pendingCleanup > 0) ? (
      <Button
        label={t('restartNow')}
        variant="secondary"
        size="sm"
        icon={<Icon icon={RotateCcw} size="sm" />}
        onClick={overlays.requestRestart}
      />
    ) : undefined;
  const visibleRestarts = summary.pendingRestarts > 0 || restarts.isLoading || restarts.error !== undefined;
  const visibleCleanup = summary.pendingCleanup > 0 || cleanup.isLoading || cleanup.error !== undefined;
  const visibleDeadLetters =
    !deadLettersUnavailable && (summary.cleanupBlocked > 0 || deadLetters.isLoading || deadLetters.error !== undefined);
  const visibleResidue = summary.residue > 0 || residue.isLoading || residue.error !== undefined;
  const hasVisibleSections = visibleRestarts || visibleCleanup || visibleDeadLetters || visibleResidue;

  return (
    <>
      <HStack width="100%" justify="center">
        <Section variant="transparent" padding={4} width="100%" maxWidth={1080}>
          <VStack gap={4} width="100%">
            <HStack gap={3} vAlign="center" wrap="wrap">
              {showTotal ? (
                <Badge variant={summary.total > 0 ? 'warning' : 'success'} label={String(summary.total)} />
              ) : null}
              <Text type="supporting" color="secondary">
                {t('description')}
              </Text>
              {restartNowAction}
            </HStack>
            {allClean ? (
              <VStack gap={2} width="100%">
                <EmptyState
                  title={t('cleanTitle')}
                  description={t('cleanDescription')}
                  icon={<Icon icon={CheckCircle2} size="lg" color="success" />}
                  isCompact
                />
                <Text type="supporting" color="secondary">
                  {t('cleanReportScope')}
                </Text>
              </VStack>
            ) : hasVisibleSections ? (
              <VStack gap={6} width="100%">
                {visibleRestarts ? (
                  <PendingRestartsSection state={sectionState(restarts)} count={summary.pendingRestarts} />
                ) : null}
                {visibleCleanup ? (
                  <PendingCleanupSection state={sectionState(cleanup)} count={summary.pendingCleanup} />
                ) : null}
                {visibleDeadLetters ? (
                  <DeadLettersSection
                    state={sectionState(deadLetters)}
                    count={summary.cleanupBlocked}
                    locale={locale}
                  />
                ) : null}
                {visibleResidue ? (
                  <ResidueSection
                    state={sectionState(residue)}
                    count={summary.residue}
                    onOpenResidue={overlays.openResidue}
                  />
                ) : null}
              </VStack>
            ) : (
              <VStack gap={2} width="100%">
                <EmptyState
                  title={t('cleanTitle')}
                  description={t('cleanDescription')}
                  icon={<Icon icon={CheckCircle2} size="lg" color="secondary" />}
                  isCompact
                />
                <Text type="supporting" color="secondary">
                  {t('cleanReportScope')}
                </Text>
              </VStack>
            )}
          </VStack>
        </Section>
      </HStack>
      {overlays.overlays}
    </>
  );
}
