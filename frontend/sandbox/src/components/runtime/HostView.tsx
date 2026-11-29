'use client';

import { useEffect, useState } from 'react';
import { useTranslations } from 'next-intl';
import { RotateCcw } from 'lucide-react';
import { VStack } from '@astryxdesign/core/VStack';
import { HStack } from '@astryxdesign/core/HStack';
import { Grid } from '@astryxdesign/core/Grid';
import { Card } from '@astryxdesign/core/Card';
import { Heading } from '@astryxdesign/core/Heading';
import { Button } from '@astryxdesign/core/Button';
import { Icon } from '@astryxdesign/core/Icon';
import { Text } from '@astryxdesign/core/Text';
import { Banner } from '@astryxdesign/core/Banner';
import { List, ListItem } from '@astryxdesign/core/List';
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

/** 空文本占位符。 */
const EMPTY_TEXT = '—';

/** 宿主视图属性。 */
export interface HostViewProps {
  /** 当前语言，用于本地时间与时长格式化。 */
  locale: string;
}

/**
 * 宿主状态视图
 *
 * 两栏并列宿主身份与健康摘要，下方单独放受管重启的后果说明与入口。
 * 重启后的恢复等待由共享任务动作承担，本视图只负责发起动作与展示结果。
 */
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
    // 查询串带 action=restart 时打开重启确认框，并删除该参数。
    if (params.get('action') === 'restart' && canRestart) {
      setConfirmOpen(true);
      writeQuery((next) => next.delete('action'), 'replace');
    }
  }, [canRestart, params]);

  useEffect(() => {
    // 健康数据到达时记录浏览器取到数据的本地时间。
    if (health.data !== undefined) setFetchedAt(new Date().toISOString());
  }, [health.data]);

  /** 打开任务托盘并发起受管重启；恢复等待与结果提示由共享任务动作完成。 */
  const restart = (): void => {
    setConfirmOpen(false);
    void actions.startRestart();
    setTaskTrayOpen(true);
  };

  return (
    <>
      <VStack gap={5}>
        <Grid columns={{ minWidth: 380, max: 2, repeat: 'fit' }} gap={5}>
          <Card padding={5}>
            <VStack gap={4}>
              <VStack gap={1}>
                <Heading level={2}>{t('hostFactsTitle')}</Heading>
                <Text type="supporting" color="secondary">{t('hostFactsDescription')}</Text>
              </VStack>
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
                      <Text type="body" hasTabularNumbers>{formatVersion(bootstrap.data?.brainVersion)}</Text>
                    </MetadataListItem>
                    <MetadataListItem label={t('routePrefix')}>
                      <HStack gap={2} vAlign="center" wrap="wrap">
                        <Text type="code" maxLines={1}>{bootstrap.data?.apiPrefix ?? EMPTY_TEXT}</Text>
                        {bootstrap.data?.apiPrefix !== undefined ? <CopyButton text={bootstrap.data.apiPrefix} label={common('copy')} /> : null}
                      </HStack>
                    </MetadataListItem>
                  </MetadataList>
                </AsyncSection>
              ) : (
                <Banner status="info" title={t('bootstrapUnavailable')} />
              )}
            </VStack>
          </Card>

          <Card padding={5}>
            <VStack gap={4}>
              <VStack gap={1}>
                <Heading level={2}>{t('hostHealth')}</Heading>
                <Text type="supporting" color="secondary">{t('healthRealtimeHint')}</Text>
              </VStack>
              {canHealth ? (
                <HealthChecks
                  variant="list"
                  status={health.data?.status}
                  statusLabel={common('status')}
                  meta={health.data !== undefined ? (
                    <HStack gap={3} wrap="wrap">
                      <Text type="supporting" hasTabularNumbers>{t('totalDuration')} {formatDuration(health.data.totalDurationMs, locale)}</Text>
                      <Text type="supporting" hasTabularNumbers>{t('fetchedAt')} {formatDateText(fetchedAt, locale)}</Text>
                    </HStack>
                  ) : undefined}
                  checks={checks}
                  locale={locale}
                  empty={<Text type="supporting" color="secondary">{t('checksEmpty')}</Text>}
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
            </VStack>
          </Card>
        </Grid>

        {canRestart ? (
          <Card padding={5}>
            <VStack gap={4}>
              <VStack gap={1}>
                <Heading level={2}>{t('restartCardTitle')}</Heading>
                <Text type="supporting" color="secondary">{t('restartCardDescription')}</Text>
              </VStack>
              <List hasDividers density="compact">
                <ListItem label={t('restartAcceptedNote')} />
                <ListItem label={t('restartConnectionNote')} />
                <ListItem label={t('restartFailedNote')} />
                <ListItem label={t('restartIdentityNote')} />
                <ListItem label={t('restartTrayNote')} />
              </List>
              <HStack>
                <Button
                  label={t('restart')}
                  variant="destructive"
                  icon={<Icon icon={RotateCcw} size="sm" />}
                  onClick={() => setConfirmOpen(true)}
                />
              </HStack>
            </VStack>
          </Card>
        ) : null}
      </VStack>

      {canRestart ? (
        <ConfirmDialog
          isOpen={confirmOpen}
          onOpenChange={setConfirmOpen}
          title={t('restartTitle')}
          description={t('restartDescription')}
          actionLabel={t('restartConfirm')}
          onAction={restart}
          tone="danger"
        />
      ) : null}
    </>
  );
}

/**
 * 把 ISO 时间格式化为当前语言文本
 *
 * @param value ISO 时间；未知时为 null
 * @param locale 当前语言
 * @returns 已格式化时间；没有数据时为占位符
 */
function formatDateText(value: string | null, locale: string): string {
  return value === null ? EMPTY_TEXT : formatDateTime(value, locale);
}
