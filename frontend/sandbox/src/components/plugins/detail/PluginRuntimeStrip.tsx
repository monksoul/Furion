'use client';

import type { ReactNode } from 'react';
import { useTranslations } from 'next-intl';
import { ArrowRight, RotateCcw } from 'lucide-react';
import { Button } from '@astryxdesign/core/Button';
import { Heading } from '@astryxdesign/core/Heading';
import { HStack } from '@astryxdesign/core/HStack';
import { Icon } from '@astryxdesign/core/Icon';
import { Section } from '@astryxdesign/core/Section';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { consoleHref } from '@/lib/api/base';
import { goToQueryUrl } from '@/lib/query';
import { useAdminBase } from '@/lib/location';
import { usePendingCleanup, usePendingRestarts, usePluginHealth, useResidue } from '@/lib/api/hooks';
import { useSession } from '@/stores/session';
import { restartReasonPresentation, residuePresentation } from '@/lib/attention-presentation';
import { restartReasonKey } from '@/lib/enums';
import { healthDotTone, type DotTone } from '@/lib/status-tone';
import { useHealthLabel } from '@/hooks/use-health-label';
import { useAttentionOverlays } from '@/hooks/use-attention-overlays';
import { StatusLabel } from '@/components/common/StatusLabel';

/** 运行状态条属性 */
export interface PluginRuntimeStripProps {
  /** 插件标识 */
  pluginId: string;
  /** 插件状态 */
  state: string;
  /** 当前语言 */
  locale: string;
}

/** 运行状态项属性 */
interface RuntimeItemProps {
  /** 项目名称 */
  label: string;
  /** 状态标签 */
  statusLabel: string;
  /** 状态点语气 */
  tone: DotTone;
  /** 下一步文案 */
  nextStep: string;
  /** 附注 */
  note?: string;
  /** 行内动作 */
  action?: ReactNode;
}

/** 运行状态项 */
function RuntimeItem({ label, statusLabel, tone, nextStep, note, action }: RuntimeItemProps) {
  return (
    <HStack gap={3} justify="between" vAlign="center" wrap="wrap" width="100%">
      <VStack gap={1}>
        <Text type="supporting">{label}</Text>
        <HStack gap={2} vAlign="center" wrap="wrap">
          <StatusLabel label={statusLabel} tone={tone} />
          {note !== undefined ? (
            <Text type="supporting" hasTabularNumbers>
              {note}
            </Text>
          ) : null}
        </HStack>
        <Text type="supporting" color="secondary">
          {nextStep}
        </Text>
      </VStack>
      {action ?? null}
    </HStack>
  );
}

/** 返回残留状态的下一步文案 */
function residueNextStep(
  status: string,
  staleBackup: boolean,
  t: ReturnType<typeof useTranslations>,
  attentionT: ReturnType<typeof useTranslations>,
  rootAttentionT: ReturnType<typeof useTranslations>,
): string {
  switch (status) {
    case 'restart-pending':
      return rootAttentionT('nextResidueRestartPending');
    case 'leak-suspected':
      return t('runtimeNextResidueLeak');
    case 'clean':
      return staleBackup ? t('runtimeNextResidueStaleBackup') : t('runtimeNextResidueClean');
    case 'no-load-context':
      return staleBackup ? t('runtimeNextResidueStaleBackup') : attentionT('residueMeaningNoLoadContext');
    case 'stale-backup':
      return t('runtimeNextResidueStaleBackup');
    default:
      return t('runtimeNextResidueUnknown');
  }
}

/** 插件运行状态条 */
export function PluginRuntimeStrip({ pluginId, state, locale }: PluginRuntimeStripProps) {
  const t = useTranslations('plugins');
  const attentionT = useTranslations('plugins.attention');
  const rootAttentionT = useTranslations('attention');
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
  const residueView = residueEntry !== null ? residuePresentation(residueEntry.status, residueEntry.staleBackup) : null;
  const residueAbnormal =
    residueEntry !== null &&
    (residueEntry.staleBackup || (residueEntry.status !== 'clean' && residueEntry.status !== 'no-load-context'));
  const healthEntry = health.data !== undefined && health.data.status !== 'healthy' ? health.data : null;
  const needsRestart =
    restart !== null ||
    cleanupEntry !== null ||
    residueEntry?.status === 'restart-pending' ||
    residueEntry?.status === 'leak-suspected';
  if (restart === null && cleanupEntry === null && !residueAbnormal && healthEntry === null) return null;

  return (
    <>
      <Section variant="transparent" padding={4}>
        <VStack gap={3}>
          <HStack justify="between" vAlign="start" wrap="wrap" gap={2}>
            <VStack gap={1}>
              <Heading level={3} accessibilityLevel={2}>
                {t('runtimeTitle')}
              </Heading>
              <Text type="supporting" color="secondary">
                {t('runtimeDescription')}
              </Text>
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
          <VStack gap={4} width="100%">
            {healthEntry !== null ? (
              <RuntimeItem
                label={t('runtimeHealth')}
                statusLabel={healthLabel(healthEntry.status)}
                tone={healthDotTone(healthEntry.status)}
                nextStep={t('runtimeNextHealth')}
                action={
                  <Button
                    label={attentionT('openHealthDetail')}
                    variant="ghost"
                    size="sm"
                    onClick={() => overlays.openHealth(pluginId)}
                  />
                }
              />
            ) : null}
            {restart !== null ? (
              <RuntimeItem
                label={t('runtimePendingRestart')}
                statusLabel={attentionT(restartReasonKey(restart.reason))}
                tone="warning"
                note={restart.version}
                nextStep={
                  rootAttentionT(restartReasonPresentation(restart.reason).nextStepKey) +
                  (overlays.canRestart ? '' : ' ' + attentionT('restartPermissionMissing'))
                }
              />
            ) : null}
            {cleanupEntry !== null ? (
              <RuntimeItem
                label={attentionT('pendingCleanup')}
                statusLabel={attentionT('pendingCleanup')}
                tone="neutral"
                nextStep={
                  t('runtimeNextCleanup') + (overlays.canRestart ? '' : ' ' + attentionT('restartPermissionMissing'))
                }
              />
            ) : null}
            {residueEntry !== null && residueView !== null ? (
              <RuntimeItem
                label={t('runtimeResidue')}
                statusLabel={attentionT(residueView.labelKey)}
                tone={residueView.tone}
                nextStep={residueNextStep(residueEntry.status, residueEntry.staleBackup, t, attentionT, rootAttentionT)}
                action={
                  <Button
                    label={attentionT('viewResidueDiagnostics')}
                    variant="ghost"
                    size="sm"
                    onClick={() => overlays.openResidue(pluginId)}
                  />
                }
              />
            ) : null}
          </VStack>
        </VStack>
      </Section>
      {overlays.overlays}
    </>
  );
}
