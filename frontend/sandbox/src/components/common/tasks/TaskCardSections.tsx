'use client';

import { useLocale, useTranslations } from 'next-intl';
import { Ban, ExternalLink, RotateCcw, X } from 'lucide-react';
import { Button } from '@astryxdesign/core/Button';
import { Code } from '@astryxdesign/core/Code';
import { Grid } from '@astryxdesign/core/Grid';
import { HStack } from '@astryxdesign/core/HStack';
import { Icon } from '@astryxdesign/core/Icon';
import { Spinner } from '@astryxdesign/core/Spinner';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { consoleHref } from '@/lib/api/base';
import { ApiError } from '@/lib/errors';
import { capitalize, formatDateTime } from '@/lib/format';
import { useAdminBase } from '@/lib/location';
import { goToQueryUrl } from '@/lib/query';
import { restartRequiredForCode } from '@/lib/tasks/task-feedback';
import { cancelTask, useTaskActions } from '@/lib/tasks/use-task-actions';
import { useUi } from '@/stores/ui';
import { taskStatusDotTone } from '@/lib/status-tone';
import { isTaskFollowUpVisible } from '@/features/tasks/task-follow-up';
import type { TaskRecord } from '@/stores/tasks';
import { Diagnostics } from '@/components/common/Diagnostics';
import { OperationReceiptView } from '@/components/common/OperationReceiptView';
import { StatusLabel } from '@/components/common/StatusLabel';
import { statusIcon, statusKey } from '@/components/common/tasks/task-card-model';

/** 重启任务的目标标识 */
const HOST_TARGET = 'host';

/** 状态头属性 */
interface TaskCardHeaderProps {
  /** 任务记录 */
  task: TaskRecord;
  /** 是否为托盘完整版 */
  isTray: boolean;
  /** 当前语言 */
  locale: string;
}

/** 卡片状态头 */
export function TaskCardHeader({ task, isTray, locale }: TaskCardHeaderProps) {
  const t = useTranslations('task');
  const rootT = useTranslations();
  const kindLabel = t('kind' + capitalize(task.kind));
  const targetLabel = task.targetLabel === HOST_TARGET ? rootT('common.hostScope') : task.targetLabel;
  const startedAt = formatDateTime(new Date(task.startedAt).toISOString(), locale);
  const finishedAt = task.finishedAt !== null ? formatDateTime(new Date(task.finishedAt).toISOString(), locale) : null;
  return (
    <>
      <HStack gap={2} vAlign={isTray ? 'start' : 'center'} justify="between" wrap="wrap">
        <HStack gap={2} vAlign="center">
          <Icon icon={statusIcon(task.status)} size="sm" />
          <VStack gap={0.5}>
            {isTray ? (
              <Text type="body" weight="semibold">
                {kindLabel} · {targetLabel}
              </Text>
            ) : null}
            {isTray ? (
              <Text type="supporting" color="secondary" role="status" aria-live="polite" aria-atomic>
                {t(task.stage)}
              </Text>
            ) : (
              <Text type="body" weight="semibold">
                {t(task.stage)}
              </Text>
            )}
          </VStack>
        </HStack>
        <StatusLabel label={t(statusKey(task.status))} tone={taskStatusDotTone(task.status)} />
      </HStack>
      {isTray ? (
        <Text type="supporting" color="secondary" hasTabularNumbers>
          {t('startedAt')}: {startedAt}
          {finishedAt !== null ? ' · ' + t('finishedAt') + ': ' + finishedAt : ''}
        </Text>
      ) : null}
    </>
  );
}

/** 回执或错误区属性 */
interface TaskCardOutcomeProps {
  /** 任务记录 */
  task: TaskRecord;
  /** 是否为托盘完整版 */
  isTray: boolean;
  /** 是否具备重启宿主权限 */
  canRestart: boolean;
  /** 打开重启确认的回调 */
  onRestart: () => void;
}

/** 回执或错误区 */
export function TaskCardOutcome({ task, isTray, canRestart, onRestart }: TaskCardOutcomeProps) {
  const t = useTranslations('task');
  const rootT = useTranslations();
  const needsRestart = task.error !== null && restartRequiredForCode(task.error.code);
  if (task.receipt !== null) {
    return <OperationReceiptView receipt={task.receipt} canRestart={canRestart} onRestart={onRestart} />;
  }
  if (task.error === null) return null;
  return (
    <VStack gap={1}>
      <Text type="body" color="secondary">
        {rootT(task.error.messageKey ?? 'errors.unknown.message')}
      </Text>
      {task.error.nextStepKey !== undefined ? (
        <Text type="supporting" color="secondary">
          {t('nextStep')}: {rootT(task.error.nextStepKey)}
        </Text>
      ) : null}
      {needsRestart && canRestart ? (
        <Button
          label={t('restartHostNow')}
          variant="secondary"
          size="sm"
          icon={<Icon icon={RotateCcw} size="sm" />}
          onClick={onRestart}
        />
      ) : null}
      {isTray ? (
        task.error.code !== null || task.error.traceId !== null ? (
          <Diagnostics
            error={
              new ApiError({
                status: task.error.status ?? 0,
                code: task.error.code,
                traceId: task.error.traceId,
                message: task.error.message,
                kind: 'problem',
              })
            }
          />
        ) : null
      ) : task.error.code !== null ? (
        <Code>{task.error.code}</Code>
      ) : null}
    </VStack>
  );
}

/** 任务提示区属性 */
interface TaskCardNotesProps {
  /** 任务记录 */
  task: TaskRecord;
  /** 卸载已受理但尚未完成 */
  uninstallingAccepted: boolean;
  /** 需要重新选择文件 */
  reselectFile: boolean;
}

/** 任务提示区 */
export function TaskCardNotes({ task, uninstallingAccepted, reselectFile }: TaskCardNotesProps) {
  const t = useTranslations('task');
  const locale = useLocale();
  const instanceBefore = task.instanceIdBefore ?? null;
  const instanceAfter = task.instanceIdAfter ?? null;
  return (
    <>
      {task.kind === 'restart' && (instanceBefore !== null || instanceAfter !== null) ? (
        <VStack gap={1}>
          <Grid columns={{ minWidth: 140, max: 2, repeat: 'fit' }} gap={3}>
            <VStack gap={0.5}>
              <Text type="supporting" color="secondary">
                {t('restartInstanceBefore')}
              </Text>
              <Text type="code" maxLines={1}>
                {instanceBefore ?? '—'}
              </Text>
            </VStack>
            <VStack gap={0.5}>
              <Text type="supporting" color="secondary">
                {t('restartInstanceAfter')}
              </Text>
              <Text type="code" maxLines={1}>
                {instanceAfter ?? '—'}
              </Text>
            </VStack>
          </Grid>
          <Text type="supporting" color="secondary">
            {instanceBefore !== null && instanceAfter !== null
              ? instanceBefore === instanceAfter
                ? t('restartInstanceUnchanged')
                : t('restartInstanceChanged')
              : t('restartInstanceUnknown')}
          </Text>
          {task.hostStartedAtUtc ? (
            <Text type="supporting" color="secondary" hasTabularNumbers>
              {t('restartInstanceStartedAt')}: {formatDateTime(task.hostStartedAtUtc, locale)}
            </Text>
          ) : null}
        </VStack>
      ) : null}
      {task.status === 'interrupted' && task.file === null && task.feed == null ? (
        <VStack gap={0.5}>
          <Text type="supporting" color="secondary">
            {t('fileUnavailable')}
          </Text>
          <Text type="supporting" color="secondary">
            {t('fileUnavailableNext')}
          </Text>
        </VStack>
      ) : null}
      {task.kind === 'uninstall' && (task.status === 'running' || task.status === 'waiting') ? (
        <Text type="supporting" color="secondary">
          {t('uninstallCannotCancel')}
        </Text>
      ) : null}
      {uninstallingAccepted ? (
        <Text type="supporting" color="secondary">
          {t('uninstallingNote')}
        </Text>
      ) : null}
      {reselectFile ? (
        <VStack gap={0.5}>
          <Text type="supporting" color="secondary">
            {t('reselectFile')}
          </Text>
          <Text type="supporting" color="secondary">
            {t('reselectFileNext')}
          </Text>
        </VStack>
      ) : null}
      {isTaskFollowUpVisible(task) ? (
        <HStack gap={2} vAlign="center">
          <Spinner size="sm" aria-label={t('followUpChecking')} />
          <Text type="supporting" color="secondary">
            {t('followUpChecking')}
          </Text>
        </HStack>
      ) : null}
    </>
  );
}

/** 动作区属性 */
interface TaskCardActionsProps {
  /** 任务记录 */
  task: TaskRecord;
  /** 是否为托盘完整版 */
  isTray: boolean;
  /** 是否允许移除 */
  canRemove: boolean;
  /** 行内变体是否显示移除按钮 */
  showInlineRemove: boolean;
  /** 卸载目标是否已不存在 */
  targetGone: boolean;
  /** 从托盘移除该任务 */
  onRemove: () => void;
  /** 当前语言 */
  locale: string;
}

/** 动作区 */
export function TaskCardActions({
  task,
  isTray,
  canRemove,
  showInlineRemove,
  targetGone,
  onRemove,
  locale,
}: TaskCardActionsProps) {
  const t = useTranslations('task');
  const common = useTranslations('common');
  const base = useAdminBase(locale);
  const actions = useTaskActions();
  const setTaskTrayOpen = useUi((state) => state.setTaskTrayOpen);
  const openTarget = (href: string): void => {
    setTaskTrayOpen(false);
    goToQueryUrl(href);
  };
  return (
    <>
      {task.resultPlugins.length > 0 ? (
        <Text type="supporting" color="secondary" maxLines={isTray ? 0 : 2}>
          {t('affectedPlugins')}: {task.resultPlugins.join(', ')}
        </Text>
      ) : null}
      <HStack gap={1} wrap="wrap">
        {task.canCancel ? (
          <Button
            label={t('cancel')}
            variant="ghost"
            size="sm"
            icon={<Icon icon={Ban} size="sm" />}
            onClick={() => cancelTask(task.id)}
          />
        ) : null}
        {(task.status === 'error' || task.status === 'interrupted') && (task.file !== null || task.feed != null) ? (
          <Button
            label={common('retry')}
            variant="secondary"
            size="sm"
            icon={<Icon icon={RotateCcw} size="sm" />}
            onClick={() => actions.retryPackage(task.id)}
          />
        ) : null}
        {isTray ? (
          <>
            {task.targetId !== null && !targetGone ? (
              <Button
                label={t('openTarget')}
                variant="ghost"
                size="sm"
                icon={<Icon icon={ExternalLink} size="sm" />}
                onClick={() =>
                  openTarget(
                    consoleHref(base, locale, 'plugins?view=detail&id=' + encodeURIComponent(task.targetId ?? '')),
                  )
                }
              />
            ) : null}
            {task.kind === 'restart' ? (
              <Button
                label={t('openTarget')}
                variant="ghost"
                size="sm"
                onClick={() => openTarget(consoleHref(base, locale, 'runtime?view=host'))}
              />
            ) : null}
            {canRemove ? (
              <Button
                label={common('remove')}
                variant="ghost"
                size="sm"
                icon={<Icon icon={X} size="sm" />}
                onClick={onRemove}
              />
            ) : null}
          </>
        ) : null}
        {!isTray && canRemove && showInlineRemove ? (
          <Button
            label={common('remove')}
            variant="ghost"
            size="sm"
            icon={<Icon icon={X} size="sm" />}
            onClick={onRemove}
          />
        ) : null}
      </HStack>
    </>
  );
}
