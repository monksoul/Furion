'use client';

import type { SWRResponse } from 'swr';
import { useTranslations } from 'next-intl';
import { CheckCircle2, RotateCcw } from 'lucide-react';
import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { Card } from '@astryxdesign/core/Card';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Grid } from '@astryxdesign/core/Grid';
import { HStack } from '@astryxdesign/core/HStack';
import { Heading } from '@astryxdesign/core/Heading';
import { Icon } from '@astryxdesign/core/Icon';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import {
  isCleanupDeadLettersUnavailable,
  useCleanupDeadLetters,
  usePendingCleanup,
  usePendingRestarts,
  useResidue
} from '@/lib/api/hooks';
import type { ApiError } from '@/lib/errors';
import { buildAttentionItems, isLedgerAttentionClear, summarizeAttention } from '@/lib/attention-summary';
import { useAttentionOverlays } from '@/hooks/use-attention-overlays';
import { PendingRestartsSection } from '@/components/plugins/attention/PendingRestartsSection';
import { PendingCleanupSection } from '@/components/plugins/attention/PendingCleanupSection';
import { DeadLettersSection } from '@/components/plugins/attention/DeadLettersSection';
import { ResidueSection } from '@/components/plugins/attention/ResidueSection';
import type { AttentionSectionState } from '@/components/plugins/attention/AttentionSectionCard';

/** 插件待处理视图属性。 */
interface PluginsAttentionViewProps {
  /** 当前语言。 */
  locale: string;
}

/** 把 SWR 查询折叠成区块需要的四态。 */
function sectionState<T>(query: SWRResponse<T[], ApiError>): AttentionSectionState<T> {
  return {
    data: query.data,
    isLoading: query.isLoading,
    isValidating: query.isValidating,
    error: query.error,
    onRetry: () => void query.mutate()
  };
}

/**
 * 插件待处理视图
 *
 * 四个区块各自取数、加载与失败：待重启、待清理、清理已放弃与卸载残留。
 * 区块头显示数量与一句含义；页面总数与总览 Attention 共用 `lib/attention-summary` 的口径。
 * 只有四个查询都成功且确实没有待处理项时才显示“全部干净”。
 */
export function PluginsAttentionView({ locale }: PluginsAttentionViewProps) {
  const t = useTranslations('plugins.attention');
  const restarts = usePendingRestarts();
  const cleanup = usePendingCleanup();
  // 旧宿主没有死信端点（404）时整块隐藏；403 是权限异常，按错误展示。
  const deadLetters = useCleanupDeadLetters();
  const residue = useResidue();
  const overlays = useAttentionOverlays(locale);
  const restartsData = restarts.data ?? [];
  const cleanupData = cleanup.data ?? [];
  const deadLettersData = deadLetters.data ?? [];
  const residueEntries = residue.data ?? [];
  const deadLettersUnavailable = isCleanupDeadLettersUnavailable(deadLetters.error);
  const summary = summarizeAttention(buildAttentionItems({
    restarts: restartsData,
    cleanup: cleanupData,
    deadLetters: deadLettersData,
    residue: residueEntries
  }));
  const deadLettersReady = deadLetters.data !== undefined || deadLettersUnavailable;
  const queriesReady = restarts.data !== undefined
    && cleanup.data !== undefined
    && residue.data !== undefined
    && deadLettersReady;
  const queriesFailed = restarts.error !== undefined
    || cleanup.error !== undefined
    || residue.error !== undefined
    || (deadLetters.error !== undefined && !deadLettersUnavailable);
  // 空残留报告只表示本进程没有报告，不按零残留处理；报告存在且逐条 clean 才算干净。
  const allClean = queriesReady
    && !queriesFailed
    && isLedgerAttentionClear({
      restarts: restartsData,
      cleanup: cleanupData,
      deadLetters: deadLettersData,
      residue: residueEntries
    });
  const showTotal = queriesReady && !queriesFailed;
  const restartAction = overlays.canRestart && summary.pendingRestarts > 0 ? (
    <Button label={t('restartNow')} variant="secondary" size="sm" icon={<Icon icon={RotateCcw} size="sm" />} onClick={overlays.requestRestart} />
  ) : undefined;

  return (
    <>
      <VStack gap={5} width="100%">
        <Card padding={5}>
          <VStack gap={3}>
            <VStack gap={1}>
              <HStack gap={2} vAlign="center" wrap="wrap">
                <Heading level={2}>{t('title')}</Heading>
                {showTotal ? <Badge variant={summary.total > 0 ? 'warning' : 'success'} label={String(summary.total)} /> : null}
              </HStack>
              <Text type="supporting" color="secondary">{t('description')}</Text>
            </VStack>
            {allClean ? (
              <VStack gap={1}>
                <EmptyState title={t('cleanTitle')} description={t('cleanDescription')} icon={<Icon icon={CheckCircle2} size="lg" color="success" />} isCompact />
                <Text type="supporting" color="secondary">{t('cleanReportScope')}</Text>
              </VStack>
            ) : null}
          </VStack>
        </Card>
        <Grid columns={{ minWidth: 380, max: 2, repeat: 'fit' }} gap={5}>
          <PendingRestartsSection state={sectionState(restarts)} count={summary.pendingRestarts} restartAction={restartAction} />
          <PendingCleanupSection state={sectionState(cleanup)} count={summary.pendingCleanup} />
          {deadLettersUnavailable ? null : <DeadLettersSection state={sectionState(deadLetters)} count={summary.cleanupBlocked} locale={locale} />}
          <ResidueSection state={sectionState(residue)} count={residueEntries.length} onOpenResidue={overlays.openResidue} />
        </Grid>
      </VStack>
      {overlays.overlays}
    </>
  );
}
