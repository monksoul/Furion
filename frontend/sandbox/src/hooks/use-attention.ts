'use client';

import { useMemo } from 'react';
import { useTranslations } from 'next-intl';
import {
  isCleanupDeadLettersUnavailable,
  useCleanupDeadLetters,
  usePluginHealthList,
  usePendingCleanup,
  usePendingRestarts,
  useResidue,
} from '@/lib/api/hooks';
import { attentionPresentation, type AttentionKind } from '@/lib/attention-presentation';
import { buildAttentionItems, summarizeAttention, type AttentionItem } from '@/lib/attention-summary';

export type { AttentionItem } from '@/lib/attention-summary';

/** 待处理队列的属性 */
interface AttentionOptions {
  /** 是否读取插件相关接口 */
  plugins: boolean;
  /** 是否读取健康接口 */
  health: boolean;
}

/** 待处理队列 */
export function useAttention({ plugins, health }: AttentionOptions) {
  const restarts = usePendingRestarts(plugins);
  const cleanup = usePendingCleanup(plugins);
  const deadLetters = useCleanupDeadLetters(plugins);
  const residue = useResidue(plugins);
  const healthList = usePluginHealthList(health);
  const deadLettersUnavailable = isCleanupDeadLettersUnavailable(deadLetters.error);

  const restartsData = restarts.data;
  const cleanupData = cleanup.data;
  const deadLettersData = deadLetters.data;
  const residueData = residue.data;
  const healthData = healthList.data;

  const items = useMemo<AttentionItem[]>(
    () =>
      buildAttentionItems({
        health: healthData?.items ?? [],
        residue: residueData ?? [],
        restarts: restartsData ?? [],
        deadLetters: deadLettersUnavailable ? [] : (deadLettersData ?? []),
        cleanup: cleanupData ?? [],
      }),
    [cleanupData, deadLettersData, deadLettersUnavailable, healthData, residueData, restartsData],
  );
  const summary = useMemo(() => summarizeAttention(items), [items]);

  const errors = [
    restarts.error,
    cleanup.error,
    deadLettersUnavailable ? undefined : deadLetters.error,
    residue.error,
    healthList.error,
  ].filter((error) => error !== undefined);

  return {
    items,
    summary,
    count: summary.total,
    isLoading:
      (plugins && (restarts.isLoading || cleanup.isLoading || deadLetters.isLoading || residue.isLoading)) ||
      (health && healthList.isLoading),
    isValidating:
      restarts.isValidating ||
      cleanup.isValidating ||
      deadLetters.isValidating ||
      residue.isValidating ||
      healthList.isValidating,
    errors,
    retry: () => {
      void restarts.mutate();
      void cleanup.mutate();
      void deadLetters.mutate();
      void residue.mutate();
      void healthList.mutate();
    },
  };
}

/** 待处理事项的本地化文案 */
export interface AttentionLabels {
  /** 类型文案 */
  kindLabel: (kind: AttentionKind) => string;
  /** 状态文案 */
  statusLabel: (item: AttentionItem) => string;
}

/** 待处理事项的本地化文案 */
export function useAttentionLabels(): AttentionLabels {
  const kindT = useTranslations('attention');
  const pluginT = useTranslations('plugins.attention');
  const statusT = useTranslations('status');
  return {
    kindLabel: (kind) => kindT(attentionPresentation(kind, null).labelKey),
    statusLabel: (item) => {
      const presentation = attentionPresentation(item.kind, item.status, item.reason);
      if (presentation.statusKey === null || presentation.statusNamespace === null) return '';
      return presentation.statusNamespace === 'status'
        ? statusT(presentation.statusKey)
        : pluginT(presentation.statusKey);
    },
  };
}
