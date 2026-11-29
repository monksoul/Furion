'use client';

import type { ReactNode } from 'react';
import { useTranslations } from 'next-intl';
import { ArrowRight, RotateCcw } from 'lucide-react';
import { Button } from '@astryxdesign/core/Button';
import { Card } from '@astryxdesign/core/Card';
import { Grid } from '@astryxdesign/core/Grid';
import { Heading } from '@astryxdesign/core/Heading';
import { HStack } from '@astryxdesign/core/HStack';
import { Icon } from '@astryxdesign/core/Icon';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { consoleHref } from '@/lib/api/base';
import { goToQueryUrl } from '@/lib/query';
import { useAdminBase } from '@/lib/location';
import { usePendingCleanup, usePendingRestarts, usePluginHealth, useResidue } from '@/lib/api/hooks';
import { useSession } from '@/stores/session';
import { residuePresentation } from '@/lib/attention-presentation';
import { restartReasonKey } from '@/lib/enums';
import { healthDotTone, type DotTone } from '@/lib/status-tone';
import { useHealthLabel } from '@/hooks/use-health-label';
import { useAttentionOverlays } from '@/hooks/use-attention-overlays';
import { StatusLabel } from '@/components/common/StatusLabel';

/** 运行状态条属性。 */
export interface PluginRuntimeStripProps {
  /** 插件标识。 */
  pluginId: string;
  /** 插件状态；只有运行中的插件才有健康结果。 */
  state: string;
  /** 当前语言。 */
  locale: string;
}

/** 一条运行状态项的展示内容。 */
interface RuntimeItemProps {
  /** 项目名称。 */
  label: string;
  /** 状态标签。 */
  statusLabel: string;
  /** 状态点语气。 */
  tone: DotTone;
  /** 下一步说明。 */
  nextStep: string;
  /** 附注，例如原因或版本；没有时省略。 */
  note?: string;
  /** 行内动作；没有时省略。 */
  action?: ReactNode;
}

/** 运行状态项：名称、状态、附注、下一步与可选动作。 */
function RuntimeItem({ label, statusLabel, tone, nextStep, note, action }: RuntimeItemProps) {
  return (
    <VStack gap={1}>
      <Text type="supporting">{label}</Text>
      <HStack gap={2} vAlign="center" wrap="wrap">
        <StatusLabel label={statusLabel} tone={tone} />
        {note !== undefined ? <Text type="supporting" hasTabularNumbers>{note}</Text> : null}
      </HStack>
      <Text type="supporting" color="secondary">{nextStep}</Text>
      {action ?? null}
    </VStack>
  );
}

/**
 * 残留状态的下一步说明键。
 *
 * `clean` 只代表宿主报告已回收，不区分被折叠的未知状态；`no-load-context`
 * 不适用进程内回收判定。两者都不能被说成零残留。
 *
 * @param status 残留状态
 * @param staleBackup 是否留有旧版本副本
 * @returns `plugins` 命名空间下的说明键
 */
function residueNextStepKey(status: string, staleBackup: boolean): string {
  if (staleBackup) return 'runtimeNextResidueStaleBackup';
  switch (status) {
    case 'restart-pending': return 'runtimeNextResidueRestart';
    case 'leak-suspected': return 'runtimeNextResidueLeak';
    case 'clean': return 'runtimeNextResidueClean';
    case 'no-load-context': return 'runtimeNextResidueNoLoadContext';
    default: return 'runtimeNextResidueUnknown';
  }
}

/**
 * 插件运行状态条
 *
 * 把该插件的健康、待重启、待清理与残留报告合成一条；健康单独请求。
 * 没有任何异常时不渲染；出现任一条目时逐项给出下一步，残留的 clean 与
 * no-load-context 只陈述报告范围，不承诺零残留。
 */
export function PluginRuntimeStrip({ pluginId, state, locale }: PluginRuntimeStripProps) {
  const t = useTranslations('plugins');
  const attentionT = useTranslations('plugins.attention');
  const runtimeT = useTranslations('runtime');
  const healthLabel = useHealthLabel();
  const base = useAdminBase(locale);
  const account = useSession((session) => session.account);
  const canView = account?.capabilities.pluginsView === true;
  const canHealth = account?.capabilities.healthView === true;
  const restarts = usePendingRestarts(canView);
  const cleanup = usePendingCleanup(canView);
  const residue = useResidue(canView);
  const health = usePluginHealth(state === 'enabled' && canHealth ? pluginId : null);
  const overlays = useAttentionOverlays(locale);

  const restart = restarts.data?.find((entry) => entry.pluginId === pluginId) ?? null;
  const cleanupEntry = cleanup.data?.find((entry) => entry.pluginId === pluginId) ?? null;
  const residueEntry = residue.data?.find((entry) => entry.pluginId === pluginId) ?? null;
  const residueView = residueEntry !== null
    ? residuePresentation(residueEntry.status, residueEntry.staleBackup)
    : null;
  const residueAbnormal = residueEntry !== null
    && (residueEntry.staleBackup || (residueEntry.status !== 'clean' && residueEntry.status !== 'no-load-context'));
  const healthEntry = health.data !== undefined && health.data.status !== 'healthy' ? health.data : null;
  const needsRestart = restart !== null
    || cleanupEntry !== null
    || residueEntry?.status === 'restart-pending'
    || residueEntry?.status === 'leak-suspected';
  // 没有异常不渲染：残留报告为空、clean 或 no-load-context 都不单独构成异常。
  if (restart === null && cleanupEntry === null && !residueAbnormal && healthEntry === null) return null;

  return (
    <>
      <Card padding={4}>
        <VStack gap={3}>
          <HStack justify="between" vAlign="start" wrap="wrap" gap={2}>
            <VStack gap={1}>
              <Heading level={3}>{t('runtimeTitle')}</Heading>
              <Text type="supporting" color="secondary">{t('runtimeDescription')}</Text>
            </VStack>
            <HStack gap={1} vAlign="center" wrap="wrap">
              {needsRestart && overlays.canRestart ? (
                <Button
                  label={runtimeT('restart')}
                  variant="secondary"
                  size="sm"
                  icon={<Icon icon={RotateCcw} size="sm" />}
                  onClick={overlays.requestRestart}
                />
              ) : null}
              {canView ? (
                <Button
                  label={attentionT('viewPending')}
                  variant="ghost"
                  size="sm"
                  endContent={<Icon icon={ArrowRight} size="sm" />}
                  onClick={() => goToQueryUrl(consoleHref(base, locale, 'plugins?view=attention'))}
                />
              ) : null}
            </HStack>
          </HStack>
          <Grid columns={{ minWidth: 200, max: 4, repeat: 'fit' }} gap={4}>
            {healthEntry !== null ? (
              <RuntimeItem
                label={t('runtimeHealth')}
                statusLabel={healthLabel(healthEntry.status)}
                tone={healthDotTone(healthEntry.status)}
                nextStep={t('runtimeNextHealth')}
                action={<Button label={attentionT('openHealthDetail')} variant="ghost" size="sm" onClick={() => overlays.openHealth(pluginId)} />}
              />
            ) : null}
            {restart !== null ? (
              <RuntimeItem
                label={t('runtimePendingRestart')}
                statusLabel={attentionT(restartReasonKey(restart.reason))}
                tone="warning"
                note={restart.version}
                nextStep={t('runtimeNextRestart') + (overlays.canRestart ? '' : ' ' + attentionT('restartPermissionMissing'))}
              />
            ) : null}
            {cleanupEntry !== null ? (
              <RuntimeItem
                label={attentionT('pendingCleanup')}
                statusLabel={attentionT('pendingCleanup')}
                tone="neutral"
                nextStep={t('runtimeNextCleanup') + (overlays.canRestart ? '' : ' ' + attentionT('restartPermissionMissing'))}
              />
            ) : null}
            {residueEntry !== null && residueView !== null ? (
              <RuntimeItem
                label={t('runtimeResidue')}
                statusLabel={attentionT(residueView.labelKey)}
                tone={residueView.tone}
                nextStep={t(residueNextStepKey(residueEntry.status, residueEntry.staleBackup))}
                action={<Button label={attentionT('viewResidueDiagnostics')} variant="ghost" size="sm" onClick={() => overlays.openResidue(pluginId)} />}
              />
            ) : null}
          </Grid>
        </VStack>
      </Card>
      {overlays.overlays}
    </>
  );
}
