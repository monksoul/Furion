'use client';

import { useLocale, useTranslations } from 'next-intl';
import { HStack } from '@astryxdesign/core/HStack';
import { List, ListItem } from '@astryxdesign/core/List';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import type { Residue } from '@/lib/api/schemas';
import { residuePresentation } from '@/lib/attention-presentation';
import { formatDateTime } from '@/lib/format';
import { probeDotTone } from '@/lib/status-tone';
import { CopyButton } from '@/components/common/CopyButton';
import { StatusLabel } from '@/components/common/StatusLabel';

/** 残留诊断文案的翻译函数类型 */
type AttentionTranslator = ReturnType<typeof useTranslations<'plugins.attention'>>;

/** 插件命名空间翻译函数类型 */
type PluginsTranslator = ReturnType<typeof useTranslations<'plugins'>>;

/** 这两种残留状态需要重启宿主 */
export function needsHostRestart(status: string): boolean {
  return status === 'restart-pending' || status === 'leak-suspected';
}

/** 探针状态的显示文案 */
function probeStatusLabel(t: AttentionTranslator, status: string): string {
  if (status === 'clean') return t('probeClean');
  if (status === 'leak') return t('probeLeak');
  if (status === 'failed') return t('probeFailed');
  if (status === 'unknown') return t('probeUnknown');
  return status;
}

/** 残留来源的显示文案 */
function sourceLabel(t: AttentionTranslator, pluginsT: PluginsTranslator, source: string): string {
  switch (source) {
    case 'event-subscriptions':
      return t('residueSourceEventSubscriptions');
    case 'endpoints':
      return pluginsT('endpoints');
    case 'dynamic-services':
      return t('residueSourceDynamicServices');
    case 'in-flight-requests':
      return t('residueSourceInFlightRequests');
    case 'health-checks':
      return t('residueSourceHealthChecks');
    case 'discovery-sources':
      return t('residueSourceDiscoverySources');
    case 'runtime':
      return t('residueSourceRuntime');
    case 'static-caches':
      return t('residueSourceStaticCaches');
    case 'host-caches':
      return t('residueSourceHostCaches');
    case 'array-pools':
      return t('residueSourceArrayPools');
    case 'json':
      return t('residueSourceJson');
    case 'memory-cache':
      return t('residueSourceMemoryCache');
    case 'diagnostics-listeners':
      return t('residueSourceDiagnosticsListeners');
    case 'static-callbacks':
      return t('residueSourceStaticCallbacks');
    case 'event-listeners':
      return t('residueSourceEventListeners');
    case 'trace-listeners':
      return t('residueSourceTraceListeners');
    case 'app-context-data':
      return t('residueSourceAppContextData');
    case 'metrics':
      return t('residueSourceMetrics');
    case 'non-collectible-loads':
      return t('residueSourceNonCollectibleLoads');
    case 'native-libraries':
      return t('residueSourceNativeLibraries');
    case 'self-initiated-retirement':
      return t('residueSourceSelfInitiatedRetirement');
    case 'api-descriptions':
      return t('residueSourceApiDescriptions');
    case 'application-parts':
      return t('residueSourceApplicationParts');
    case 'authentication':
      return t('residueSourceAuthentication');
    default:
      return t('residueSourceUnknown');
  }
}

/** 残留状态的下一步文案 */
function nextStep(t: AttentionTranslator, entry: Residue): string {
  if (needsHostRestart(entry.status)) return t('nextStepRestart');
  if (entry.status === 'no-load-context') return t('nextStepNoLoadContext');
  if (entry.status === 'clean') {
    return entry.staleBackup ? t('nextStepStaleBackup') : t('nextStepClean');
  }
  return t('nextStepUnknown');
}

/** 残留报告正文属性 */
export interface ResidueDiagnosticsReportProps {
  /** 该插件的残留报告 */
  report: Residue;
  /** 是否有重启宿主权限 */
  canRestart: boolean;
}

/** 残留报告正文 */
export function ResidueDiagnosticsReport({ report, canRestart }: ResidueDiagnosticsReportProps) {
  const t = useTranslations('plugins.attention');
  const pluginsT = useTranslations('plugins');
  const common = useTranslations('common');
  const taskT = useTranslations('task');
  const locale = useLocale();
  const statusPresentation = residuePresentation(report.status, report.staleBackup);
  return (
    <VStack gap={3}>
      <VStack gap={1}>
        <Text type="supporting" color="secondary">
          {t('residueDiagnosticsDescription')}
        </Text>
        <Text type="supporting" color="secondary">
          {t('residueReportScope')}
        </Text>
      </VStack>
      <MetadataList columns={2} label={{ position: 'top' }}>
        <MetadataListItem label={t('residuePluginId')}>
          <Text type="code" maxLines={1}>
            {report.pluginId}
          </Text>
        </MetadataListItem>
        <MetadataListItem label={t('residueStatus')}>
          <StatusLabel label={t(statusPresentation.labelKey)} tone={statusPresentation.tone} />
        </MetadataListItem>
        <MetadataListItem label={t('residueStaleBackup')}>
          {report.staleBackup ? (
            <StatusLabel label={t('staleBackup')} tone="warning" />
          ) : (
            <Text type="body">{common('none')}</Text>
          )}
        </MetadataListItem>
        <MetadataListItem label={t('residueCheckedAt')}>
          <Text type="body">{formatDateTime(report.checkedAtUtc, locale)}</Text>
        </MetadataListItem>
        <MetadataListItem label={t('residueMeaning')}>
          <Text type="body">{t(statusPresentation.noteKey)}</Text>
        </MetadataListItem>
      </MetadataList>
      <VStack gap={1}>
        <Text type="label">{taskT('nextStep')}</Text>
        <Text type="body">{nextStep(t, report)}</Text>
      </VStack>
      {report.probes.length > 0 ? (
        <VStack gap={1}>
          <Text type="label">{t('probeCoverage')}</Text>
          <Text type="supporting" color="secondary">
            {t('probeCoverageDescription')}
          </Text>
          <List hasDividers density="compact">
            {report.probes.map((probe) => (
              <ListItem
                key={probe.source}
                label={sourceLabel(t, pluginsT, probe.source)}
                description={<Text type="code">{probe.source}</Text>}
                endContent={<StatusLabel label={probeStatusLabel(t, probe.status)} tone={probeDotTone(probe.status)} />}
              />
            ))}
          </List>
        </VStack>
      ) : null}
      {report.leaks.length > 0 ? (
        <VStack gap={1}>
          <Text type="label">{t('residueLeaks')}</Text>
          <List hasDividers density="compact">
            {report.leaks.map((leak) => (
              <ListItem
                key={leak.source}
                label={sourceLabel(t, pluginsT, leak.source)}
                description={
                  <VStack as="span" gap={1}>
                    <Text type="body">{leak.recommendation}</Text>
                    {leak.detail ? (
                      <HStack gap={1} vAlign="center" wrap="wrap">
                        <Text type="supporting" color="secondary">
                          {leak.detail}
                        </Text>
                        <CopyButton text={leak.detail} label={common('copy')} />
                      </HStack>
                    ) : null}
                  </VStack>
                }
                endContent={
                  leak.retainedCount !== null && leak.retainedCount !== undefined ? (
                    <Text type="supporting" color="secondary">
                      {t('retainedCount', { count: leak.retainedCount })}
                    </Text>
                  ) : null
                }
              />
            ))}
          </List>
        </VStack>
      ) : null}
      {report.suspectedCauses.length > 0 ? (
        <VStack gap={1}>
          <HStack gap={2} vAlign="center" justify="between" wrap="wrap">
            <Text type="label">{t('suspectedCauses')}</Text>
            <CopyButton text={report.suspectedCauses.join('\n')} label={common('copy')} />
          </HStack>
          <List listStyle="disc" density="compact">
            {report.suspectedCauses.map((cause) => (
              <ListItem
                key={cause}
                label={
                  <Text type="supporting" color="secondary">
                    {cause}
                  </Text>
                }
              />
            ))}
          </List>
        </VStack>
      ) : null}
      {report.deepDiagnosisHint ? (
        <VStack gap={1}>
          <Text type="label">{t('deepDiagnosisHint')}</Text>
          <HStack gap={2} vAlign="start" justify="between" wrap="wrap">
            <Text type="supporting" color="secondary">
              {report.deepDiagnosisHint}
            </Text>
            <CopyButton text={report.deepDiagnosisHint} label={common('copy')} />
          </HStack>
        </VStack>
      ) : null}
      {needsHostRestart(report.status) && !canRestart ? (
        <Text type="supporting" color="secondary">
          {t('restartPermissionMissing')}
        </Text>
      ) : null}
    </VStack>
  );
}
