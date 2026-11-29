'use client';

import { useEffect, useMemo, useState } from 'react';
import { useForm } from 'react-hook-form';
import { zodResolver } from '@hookform/resolvers/zod';
import { useTranslations } from 'next-intl';
import { ArrowUpCircle, MousePointerClick, Upload } from 'lucide-react';
import { VStack } from '@astryxdesign/core/VStack';
import { Card } from '@astryxdesign/core/Card';
import { HStack } from '@astryxdesign/core/HStack';
import { Heading } from '@astryxdesign/core/Heading';
import { Text } from '@astryxdesign/core/Text';
import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { Icon } from '@astryxdesign/core/Icon';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { consoleHref } from '@/lib/api/base';
import { goToQueryUrl } from '@/lib/query';
import { useAdminBase } from '@/lib/location';
import { usePlugins } from '@/lib/api/hooks';
import { useTaskActions } from '@/lib/tasks/use-task-actions';
import { useTasks } from '@/stores/tasks';
import { useSession } from '@/stores/session';
import { TaskInlinePanel } from '@/components/plugins/TaskInlinePanel';
import { PackageUploadFields } from '@/components/plugins/package-upload-fields';
import { PackageUploadSchema, type PackageUploadValues } from '@/components/plugins/package-upload-model';
import { LoadingSection } from '@/components/common/LoadingSection';
import { ErrorState } from '@/components/common/ErrorState';

/** 插件包上传视图属性。 */
export interface PackageUploadViewProps {
  /** 当前语言。 */
  locale: string;
  /** 上传用途：安装新插件或升级目标插件。 */
  kind: 'install' | 'upgrade';
  /** 升级目标插件 ID；安装时为 null。 */
  targetId: string | null;
}

/**
 * 安装与升级共用的插件包上传视图
 *
 * 两种用途只在选项、按钮文案与完成后的去向不同：文件选择、大小提示、
 * 特权选项门控与 409 信任/身份重试都走同一套实现，重试由任务托盘驱动。
 */
export function PackageUploadView({ locale, kind, targetId }: PackageUploadViewProps) {
  const t = useTranslations('plugins');
  const common = useTranslations('common');
  const trustT = useTranslations('plugins.trust');
  const base = useAdminBase(locale);
  const account = useSession((state) => state.account);
  const canTrust = account?.capabilities.pluginsTrust === true || account?.capabilities.pluginsManage === true;
  const plugins = usePlugins();
  const actions = useTaskActions();
  const [taskId, setTaskId] = useState<string | null>(null);
  const task = useTasks((state) => state.tasks.find((candidate) => candidate.id === taskId) ?? null);
  const target = useMemo(
    () => plugins.data?.items.find((plugin) => plugin.pluginId === targetId) ?? null,
    [plugins.data?.items, targetId]
  );
  const upgrading = kind === 'upgrade';
  const busy = task?.status === 'queued' || task?.status === 'running';
  // 上传超限时宿主回 413 纯文本，任务里保留原文；这里单独展示原文与上限口径。
  const tooLarge = task?.status === 'error' && task.error?.status === 413;
  const capabilityReady = upgrading
    ? account?.capabilities.pluginsUpgrade === true
    : account?.capabilities.pluginsInstall === true;

  const form = useForm<PackageUploadValues>({
    resolver: zodResolver(PackageUploadSchema),
    defaultValues: { file: undefined, allowUnsigned: false, confirmSystem: false, allowDowngrade: false },
    mode: 'onSubmit'
  });

  useEffect(() => {
    if (task === null) return;
    if (upgrading) {
      // 升级受理（202）只代表请求已接收，版本可能待重启生效；回到详情页看回执。
      if ((task.status === 'success' || task.status === 'accepted') && targetId !== null) {
        goToQueryUrl(consoleHref(base, locale, 'plugins?view=detail&id=' + encodeURIComponent(targetId)));
      }
      return;
    }
    if (task.status === 'success' && task.resultPlugins.length > 0) {
      const installed = task.resultPlugins[task.resultPlugins.length - 1];
      goToQueryUrl(consoleHref(base, locale, 'plugins?view=detail&id=' + encodeURIComponent(installed ?? '')));
    }
  }, [base, locale, targetId, task, upgrading]);

  if (upgrading && plugins.isLoading && plugins.data === undefined) return <LoadingSection rows={6} />;
  if (upgrading && plugins.error !== undefined && plugins.data === undefined) {
    return <ErrorState error={plugins.error} onRetry={() => void plugins.mutate()} />;
  }
  if (upgrading && target === null) {
    return (
      <EmptyState
        title={t('selectPlugin')}
        description={t('selectPluginDescription')}
        actions={<Button label={t('backToList')} variant="secondary" onClick={() => goToQueryUrl(consoleHref(base, locale, 'plugins?view=list'))} />}
        icon={<Icon icon={MousePointerClick} size="lg" color="secondary" />}
      />
    );
  }

  const onSubmit = form.handleSubmit((values) => {
    const options = upgrading
      ? { allowUnsigned: values.allowUnsigned, confirmSystem: values.confirmSystem, allowDowngrade: values.allowDowngrade }
      : { allowUnsigned: values.allowUnsigned, confirmSystem: values.confirmSystem };
    const id = upgrading && target !== null
      ? actions.startPackage('upgrade', values.file, options, target.name, target.pluginId, target.version)
      : actions.startPackage('install', values.file, options, values.file.name, null);
    setTaskId(id);
  });

  return (
    <VStack gap={5} width="100%">
      <Card padding={5}>
        <VStack gap={3}>
          <VStack gap={1}>
            <Heading level={2}>{upgrading ? t('upgradeTitle') : t('installTitle')}</Heading>
            <Text type="supporting" color="secondary">{upgrading ? t('upgradeDescription') : t('installDescription')}</Text>
            {upgrading && target !== null ? (
              <Text type="body" maxLines={1}>{target.name} · {t('upgradeForm.currentVersion')}: {target.version}</Text>
            ) : null}
            {upgrading ? (
              <Text type="supporting" color="secondary">{t('upgradeForm.targetHint')}</Text>
            ) : null}
          </VStack>
          {!upgrading && plugins.error !== undefined ? (
            <ErrorState error={plugins.error} onRetry={() => void plugins.mutate()} compact />
          ) : null}
          <VStack gap={3} as="form" onSubmit={(event) => { event.preventDefault(); void onSubmit(event); }}>
            <PackageUploadFields form={form} upgrading={upgrading} canTrust={canTrust} />
            <HStack gap={2}>
              <Button
                type="submit"
                label={upgrading ? t('upgradeForm.submit') : t('installForm.submit')}
                variant="primary"
                icon={<Icon icon={upgrading ? ArrowUpCircle : Upload} size="sm" />}
                isLoading={busy}
                isDisabled={busy || !capabilityReady}
              />
              <Button
                label={common('cancel')}
                variant="secondary"
                onClick={() => goToQueryUrl(consoleHref(base, locale, upgrading && target !== null ? 'plugins?view=detail&id=' + encodeURIComponent(target.pluginId) : 'plugins?view=list'))}
              />
            </HStack>
            {busy ? <Text type="supporting" color="secondary">{t('upload.cancelHint')}</Text> : null}
          </VStack>
        </VStack>
      </Card>

      {upgrading ? null : <InstallGuideCard />}

      {tooLarge ? (
        <Banner
          role="alert"
          status="error"
          title={t('upload.tooLargeTitle')}
          description={(
            <VStack gap={1}>
              <Text type="supporting" color="secondary">{trustT('hostMessage')}</Text>
              <Text type="code">{task?.error?.message ?? ''}</Text>
              <Text type="supporting" color="secondary">{t('upload.tooLargeHint')}</Text>
            </VStack>
          )}
          collapsible={false}
        />
      ) : null}

      {task !== null ? <TaskInlinePanel taskId={taskId} locale={locale} /> : null}
    </VStack>
  );
}

/** 安装前检查卡片：宿主的校验、签名与信任链路说明。 */
function InstallGuideCard() {
  const t = useTranslations('plugins');
  return (
    <Card padding={5}>
      <VStack gap={3}>
        <VStack gap={1}>
          <Heading level={2}>{t('installGuideTitle')}</Heading>
          <Text type="supporting" color="secondary">{t('installGuideDescription')}</Text>
        </VStack>
        <VStack gap={2}>
          <Text type="body">{t('installGuideStep1')}</Text>
          <Text type="body">{t('installGuideStep2')}</Text>
          <Text type="body">{t('installGuideStep3')}</Text>
        </VStack>
        <Text type="supporting" color="secondary">{t('installGuideNote')}</Text>
      </VStack>
    </Card>
  );
}
