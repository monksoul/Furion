'use client';

import { useEffect, useMemo, useState } from 'react';
import { useForm } from 'react-hook-form';
import { zodResolver } from '@hookform/resolvers/zod';
import { useTranslations } from 'next-intl';
import { ArrowUpCircle, MousePointerClick, Upload } from 'lucide-react';
import { VStack } from '@astryxdesign/core/VStack';
import { HStack } from '@astryxdesign/core/HStack';
import { Text } from '@astryxdesign/core/Text';
import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { Icon } from '@astryxdesign/core/Icon';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Section } from '@astryxdesign/core/Section';
import { consoleHref } from '@/lib/api/base';
import { SANDBOX_PLUGIN_ID } from '@/lib/constants';
import { goToQueryUrl } from '@/lib/query';
import { useAdminBase } from '@/lib/location';
import { usePlugins } from '@/lib/api/hooks';
import { useTaskActions } from '@/lib/tasks/use-task-actions';
import {
  clearUpgradeTaskPointer,
  readUpgradeTaskPointer,
  writeUpgradeTaskPointer,
} from '@/lib/tasks/upgrade-view-task';
import { useTasks } from '@/stores/tasks';
import { useUi } from '@/stores/ui';
import { useSession } from '@/stores/session';
import { TaskInlinePanel } from '@/components/plugins/TaskInlinePanel';
import { PackageUploadFields } from '@/components/plugins/PackageUploadFields';
import { PackageUploadSchema, type PackageUploadValues } from '@/components/plugins/package-upload-model';
import { LoadingSection } from '@/components/common/LoadingSection';
import { ErrorState } from '@/components/common/ErrorState';
import { PageSection } from '@/components/common/PageSection';

/** 插件包上传视图属性 */
export interface PackageUploadViewProps {
  /** 当前语言 */
  locale: string;
  /** 用途 */
  kind: 'install' | 'upgrade';
  /** 升级目标插件 ID */
  targetId: string | null;
  /** 窗口内嵌入时的完成或取消回调，提供时不跳转路由 */
  onClose?: () => void;
}

/** 插件包上传视图 */
export function PackageUploadView({ locale, kind, targetId, onClose }: PackageUploadViewProps) {
  const t = useTranslations('plugins');
  const common = useTranslations('common');
  const trustT = useTranslations('plugins.trust');
  const base = useAdminBase(locale);
  const account = useSession((state) => state.account);
  const canTrust = account?.capabilities.pluginsTrust === true || account?.capabilities.pluginsManage === true;
  const canViewPlugins = account?.capabilities.pluginsView === true;
  const upgrading = kind === 'upgrade';
  const needsPluginList = upgrading && targetId !== null && canViewPlugins;
  const plugins = usePlugins(needsPluginList);
  const actions = useTaskActions();
  const trayOpen = useUi((state) => state.taskTrayOpen);
  const [taskId, setTaskId] = useState<string | null>(() => (upgrading ? readUpgradeTaskPointer(targetId) : null));
  const task = useTasks((state) => state.tasks.find((candidate) => candidate.id === taskId) ?? null);
  const target = useMemo(
    () => plugins.data?.items.find((plugin) => plugin.pluginId === targetId) ?? null,
    [plugins.data?.items, targetId],
  );
  const busy = task?.status === 'queued' || task?.status === 'running';
  const systemBlocked = upgrading && target?.system === true && !canTrust;
  const tooLarge = task?.status === 'error' && task.error?.status === 413;
  const showsInlineTask = task !== null && !trayOpen;
  const capabilityReady = upgrading
    ? account?.capabilities.pluginsUpgrade === true
    : account?.capabilities.pluginsInstall === true;

  const form = useForm<PackageUploadValues>({
    resolver: zodResolver(PackageUploadSchema),
    defaultValues: { file: undefined, allowUnsigned: false, confirmSystem: false, allowDowngrade: false },
    mode: 'onSubmit',
  });

  useEffect(() => {
    if (task === null) return;
    if (upgrading) {
      if (targetId === null) return;
      const settled =
        task.status === 'success' ||
        task.status === 'accepted' ||
        task.status === 'pending' ||
        task.status === 'blocked';
      if (!settled) {
        if (task.status === 'error' || task.status === 'canceled') clearUpgradeTaskPointer();
        return;
      }
      clearUpgradeTaskPointer();
      if (onClose !== undefined) {
        onClose();
        return;
      }
      goToQueryUrl(
        consoleHref(
          base,
          locale,
          canViewPlugins ? 'plugins?view=detail&id=' + encodeURIComponent(targetId) : 'overview',
        ),
      );
      return;
    }
    if (task.status === 'success' && task.resultPlugins.length > 0) {
      if (onClose !== undefined) {
        onClose();
        return;
      }
      const installed = task.resultPlugins[task.resultPlugins.length - 1];
      goToQueryUrl(
        consoleHref(
          base,
          locale,
          canViewPlugins ? 'plugins?view=detail&id=' + encodeURIComponent(installed ?? '') : 'overview',
        ),
      );
    }
  }, [base, canViewPlugins, locale, onClose, targetId, task, upgrading]);

  if (upgrading && targetId === null) {
    return (
      <EmptyState
        title={t('upgradeForm.targetMissing')}
        description={t('upgradeForm.targetMissingDescription')}
        actions={
          <Button
            label={t('backToList')}
            variant="secondary"
            onClick={() => goToQueryUrl(consoleHref(base, locale, canViewPlugins ? 'plugins?view=list' : 'overview'))}
          />
        }
        icon={<Icon icon={MousePointerClick} size="lg" color="secondary" />}
      />
    );
  }
  if (needsPluginList && plugins.isLoading && plugins.data === undefined) {
    return <LoadingSection rows={6} />;
  }
  if (needsPluginList && plugins.error !== undefined && plugins.data === undefined) {
    return <ErrorState error={plugins.error} onRetry={() => void plugins.mutate()} />;
  }
  if (upgrading && canViewPlugins && target === null) {
    return (
      <EmptyState
        title={t('selectPlugin')}
        description={t('selectPluginDescription')}
        actions={
          <Button
            label={t('backToList')}
            variant="secondary"
            onClick={() => goToQueryUrl(consoleHref(base, locale, 'plugins?view=list'))}
          />
        }
        icon={<Icon icon={MousePointerClick} size="lg" color="secondary" />}
      />
    );
  }

  const cancelPath = upgrading
    ? targetId !== null && canViewPlugins
      ? 'plugins?view=detail&id=' + encodeURIComponent(targetId)
      : 'overview'
    : canViewPlugins
      ? 'plugins?view=list'
      : 'overview';
  const upgradeTargetId = target?.pluginId ?? targetId;

  const onSubmit = form.handleSubmit((values) => {
    const options = upgrading
      ? {
          allowUnsigned: values.allowUnsigned,
          confirmSystem: values.confirmSystem,
          allowDowngrade: values.allowDowngrade,
        }
      : { allowUnsigned: values.allowUnsigned, confirmSystem: values.confirmSystem };
    const id =
      upgrading && upgradeTargetId !== null
        ? actions.startPackage(
            'upgrade',
            values.file,
            options,
            target?.name ?? upgradeTargetId,
            upgradeTargetId,
            target?.version ?? null,
          )
        : actions.startPackage('install', values.file, options, values.file.name, null);
    setTaskId(id);
    if (upgrading && upgradeTargetId !== null) writeUpgradeTaskPointer(upgradeTargetId, id);
  });

  return (
    <HStack width="100%" justify="center">
      <VStack gap={0} width="100%" maxWidth={880}>
        <PageSection
          title={upgrading ? t('upgradeTitle') : t('installTitle')}
          description={upgrading ? t('upgradeDescription') : t('installDescription')}
        >
          <VStack gap={3}>
            {upgrading && targetId !== null ? (
              <VStack gap={1}>
                <Text type="body" maxLines={1}>
                  {target !== null
                    ? target.name + ' · ' + t('upgradeForm.currentVersion') + ': ' + target.version
                    : t('upgradeForm.targetId', { id: targetId })}
                </Text>
                <Text type="supporting" color="secondary">
                  {t('upgradeForm.targetHint')}
                </Text>
                {target === null ? (
                  <Text type="supporting" color="secondary">
                    {t('upgradeForm.targetUnavailable')}
                  </Text>
                ) : null}
                {target?.pluginId === SANDBOX_PLUGIN_ID ? (
                  <Text type="supporting" color="secondary">
                    {t('selfOperationPrefacing')}
                  </Text>
                ) : null}
              </VStack>
            ) : null}
            {systemBlocked ? (
              <Banner
                status="warning"
                title={t('systemTrustRequiredTitle')}
                description={t('systemTrustRequiredDescription')}
              />
            ) : null}
            <VStack
              gap={3}
              as="form"
              onSubmit={(event) => {
                event.preventDefault();
                void onSubmit(event);
              }}
            >
              <PackageUploadFields form={form} upgrading={upgrading} canTrust={canTrust} />
              <HStack gap={2}>
                <Button
                  type="submit"
                  label={upgrading ? t('upgradeForm.submit') : t('installForm.submit')}
                  variant="primary"
                  icon={<Icon icon={upgrading ? ArrowUpCircle : Upload} size="sm" />}
                  isLoading={busy}
                  isDisabled={busy || !capabilityReady || systemBlocked}
                />
                <Button
                  label={common('cancel')}
                  variant="secondary"
                  onClick={() => {
                    clearUpgradeTaskPointer();
                    if (onClose !== undefined) {
                      onClose();
                      return;
                    }
                    goToQueryUrl(consoleHref(base, locale, cancelPath));
                  }}
                />
              </HStack>
              {busy ? (
                <Text type="supporting" color="secondary">
                  {t('upload.cancelHint')}
                </Text>
              ) : null}
            </VStack>
            {tooLarge ? (
              <Banner
                role="alert"
                status="error"
                title={t('upload.tooLargeTitle')}
                description={
                  <VStack gap={1}>
                    <Text type="supporting" color="secondary">
                      {trustT('hostMessage')}
                    </Text>
                    <Text type="code">{task?.error?.message ?? ''}</Text>
                    <Text type="supporting" color="secondary">
                      {t('upload.tooLargeHint')}
                    </Text>
                  </VStack>
                }
                collapsible={false}
              />
            ) : null}
          </VStack>
        </PageSection>
        {upgrading ? null : <InstallGuideSection />}
        {showsInlineTask ? (
          <Section variant="transparent" padding={4}>
            <TaskInlinePanel taskId={taskId} locale={locale} />
          </Section>
        ) : null}
      </VStack>
    </HStack>
  );
}

/** 安装前检查分区 */
function InstallGuideSection() {
  const t = useTranslations('plugins');
  return (
    <PageSection title={t('installGuideTitle')} description={t('installGuideDescription')}>
      <VStack gap={3}>
        <VStack gap={2}>
          <Text type="body">{t('installGuideStep1')}</Text>
          <Text type="body">{t('installGuideStep2')}</Text>
          <Text type="body">{t('installGuideStep3')}</Text>
        </VStack>
        <Text type="supporting" color="secondary">
          {t('installGuideNote')}
        </Text>
      </VStack>
    </PageSection>
  );
}
