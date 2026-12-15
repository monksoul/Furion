'use client';

import { useEffect, useState } from 'react';
import { useTranslations } from 'next-intl';
import { Info, RotateCcw } from 'lucide-react';
import { VStack } from '@astryxdesign/core/VStack';
import { HStack } from '@astryxdesign/core/HStack';
import { Grid } from '@astryxdesign/core/Grid';
import { Collapsible } from '@astryxdesign/core/Collapsible';
import { Button } from '@astryxdesign/core/Button';
import { Icon } from '@astryxdesign/core/Icon';
import { Text } from '@astryxdesign/core/Text';
import { Banner } from '@astryxdesign/core/Banner';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { useQueryParams, writeQuery } from '@/lib/query';
import { useBootstrap, useHostHealth } from '@/lib/api/hooks';
import { useSession } from '@/stores/session';
import { useTaskActions } from '@/lib/tasks/use-task-actions';
import { useUi } from '@/stores/ui';
import { formatDateTime, formatDuration, formatVersion } from '@/lib/format';
import { AsyncSection } from '@/components/common/AsyncSection';
import { HealthChecks } from '@/components/common/health/HealthChecks';
import { LoadingSection } from '@/components/common/LoadingSection';
import { ConfirmDialog } from '@/components/common/ConfirmDialog';
import { CopyButton } from '@/components/common/CopyButton';
import { PageSection } from '@/components/common/PageSection';

/** 空值占位符 */
const EMPTY_TEXT = '—';

/** 宿主视图属性 */
export interface HostViewProps {
  /** 当前语言 */
  locale: string;
}

/** 宿主状态视图 */
export function HostView({ locale }: HostViewProps) {
  const t = useTranslations('runtime');
  const common = useTranslations('common');
  const params = useQueryParams();
  const account = useSession((state) => state.account);
  const canPlugins = account?.capabilities.pluginsView === true;
  const bootstrap = useBootstrap({ enabled: canPlugins });
  const canHealth = account?.capabilities.healthView === true;
  const health = useHostHealth(canHealth);
  const canRestart = account?.capabilities.hostRestart === true;
  const actions = useTaskActions();
  const setTaskTrayOpen = useUi((state) => state.setTaskTrayOpen);
  const [confirmOpen, setConfirmOpen] = useState(false);
  const [fetchedAt, setFetchedAt] = useState<string | null>(null);
  const checks = health.data?.checks ?? [];

  useEffect(() => {
    if (params.get('action') === 'restart' && canRestart) {
      setConfirmOpen(true);
      writeQuery((next) => next.delete('action'), 'replace');
    }
  }, [canRestart, params]);

  useEffect(() => {
    if (health.data !== undefined) setFetchedAt(new Date().toISOString());
  }, [health.data]);

  const restart = (): void => {
    setConfirmOpen(false);
    void actions.startRestart();
    setTaskTrayOpen(true);
  };

  const hostIdentityItems = (
    <>
      {health.data?.instanceId !== null && health.data?.instanceId !== undefined ? (
        <MetadataListItem label={t('hostInstanceId')}>
          <HStack gap={2} vAlign="center" wrap="wrap">
            <Text type="code" maxLines={1}>
              {health.data.instanceId}
            </Text>
            <CopyButton text={health.data.instanceId} label={common('copy')} />
          </HStack>
        </MetadataListItem>
      ) : null}
      {health.data?.startedAtUtc !== null && health.data?.startedAtUtc !== undefined ? (
        <MetadataListItem label={t('hostStartedAt')}>
          <Text type="body" hasTabularNumbers>
            {formatDateTime(health.data.startedAtUtc, locale)}
          </Text>
        </MetadataListItem>
      ) : null}
    </>
  );

  return (
    <>
      <VStack gap={0}>
        <Grid columns={{ minWidth: 380, max: 2, repeat: 'fit' }} gap={0}>
          <PageSection title={t('hostFactsTitle')} description={t('hostFactsDescription')}>
            {canPlugins ? (
              <AsyncSection
                isLoading={bootstrap.isLoading}
                isValidating={bootstrap.isValidating}
                error={bootstrap.error}
                hasData={bootstrap.data !== undefined}
                onRetry={() => void bootstrap.mutate()}
                skeleton={<LoadingSection rows={3} compact />}
              >
                <MetadataList columns={1} label={{ position: 'start' }}>
                  <MetadataListItem label={t('brainVersion')}>
                    <Text type="body" hasTabularNumbers>
                      {formatVersion(bootstrap.data?.brainVersion)}
                    </Text>
                  </MetadataListItem>
                  <MetadataListItem label={t('routePrefix')}>
                    <HStack gap={2} vAlign="center" wrap="wrap">
                      <Text type="code" maxLines={1}>
                        {bootstrap.data?.apiPrefix ?? EMPTY_TEXT}
                      </Text>
                      {bootstrap.data?.apiPrefix !== undefined ? (
                        <CopyButton text={bootstrap.data.apiPrefix} label={common('copy')} />
                      ) : null}
                    </HStack>
                  </MetadataListItem>
                  {hostIdentityItems}
                </MetadataList>
              </AsyncSection>
            ) : (
              <VStack gap={3}>
                <Banner status="info" title={t('bootstrapUnavailable')} />
                <MetadataList columns={1} label={{ position: 'start' }}>
                  {hostIdentityItems}
                </MetadataList>
              </VStack>
            )}
          </PageSection>

          <PageSection title={t('hostHealth')} description={t('healthRealtimeHint')}>
            {canHealth ? (
              <HealthChecks
                variant="list"
                status={health.data?.status}
                statusLabel={common('status')}
                meta={
                  health.data !== undefined ? (
                    <HStack gap={3} wrap="wrap">
                      <Text type="supporting" hasTabularNumbers>
                        {t('totalDuration')} {formatDuration(health.data.totalDurationMs, locale)}
                      </Text>
                      <Text type="supporting" hasTabularNumbers>
                        {t('fetchedAt')} {formatDateText(fetchedAt, locale)}
                      </Text>
                    </HStack>
                  ) : undefined
                }
                checks={checks}
                locale={locale}
                empty={
                  <Text type="supporting" color="secondary">
                    {t('checksEmpty')}
                  </Text>
                }
                error={health.error}
                onRetry={() => void health.mutate()}
                isLoading={health.isLoading}
                isValidating={health.isValidating}
                hasData={health.data !== undefined}
                loadingRows={4}
              />
            ) : (
              <Banner status="info" title={t('healthUnavailable')} />
            )}
          </PageSection>
        </Grid>

        {canRestart ? (
          <PageSection title={t('restartCardTitle')} description={t('restartCardDescription')}>
            <VStack gap={4} maxWidth={760}>
              <Banner
                status="warning"
                title={t('restartWarningTitle')}
                description={t('restartWarningDescription')}
                collapsible={false}
              />
              <Collapsible
                defaultIsOpen={false}
                trigger={
                  <Text type="body" weight="semibold">
                    {t('restartDetailsTitle')}
                  </Text>
                }
              >
                <VStack gap={2} paddingBlockStart={2}>
                  {[
                    'restartAcceptedNote',
                    'restartConnectionNote',
                    'restartFailedNote',
                    'restartIdentityNote',
                    'restartTrayNote',
                    ...(canHealth ? [] : ['restartNoHealthNote']),
                  ].map((key) => (
                    <HStack key={key} gap={2} vAlign="start">
                      <Icon icon={Info} size="sm" color="secondary" />
                      <Text type="supporting" color="secondary">
                        {t(key)}
                      </Text>
                    </HStack>
                  ))}
                </VStack>
              </Collapsible>
              <HStack>
                <Button
                  label={t('restart')}
                  variant="destructive"
                  icon={<Icon icon={RotateCcw} size="sm" />}
                  onClick={() => setConfirmOpen(true)}
                />
              </HStack>
            </VStack>
          </PageSection>
        ) : null}
      </VStack>

      {canRestart ? (
        <ConfirmDialog
          isOpen={confirmOpen}
          onOpenChange={setConfirmOpen}
          title={t('restartTitle')}
          description={canHealth ? t('restartDescription') : t('restartDescription') + ' ' + t('restartNoHealthNote')}
          actionLabel={t('restartConfirm')}
          onAction={restart}
          tone="danger"
        />
      ) : null}
    </>
  );
}

/** 把 ISO 时间格式化为当前语言文本 */
function formatDateText(value: string | null, locale: string): string {
  return value === null ? EMPTY_TEXT : formatDateTime(value, locale);
}
