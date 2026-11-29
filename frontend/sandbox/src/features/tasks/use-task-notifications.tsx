'use client';

import { useCallback, useMemo } from 'react';
import { useTranslations } from 'next-intl';
import { Button } from '@astryxdesign/core/Button';
import { VStack } from '@astryxdesign/core/VStack';
import { Text } from '@astryxdesign/core/Text';
import { useToast } from '@astryxdesign/core/Toast';
import { ApiError } from '@/lib/errors';
import type { OperationReceipt } from '@/lib/tasks/receipt';
import { toTaskError } from '@/lib/tasks/task-feedback';
import { openTaskTray } from '@/stores/ui';

/** 任务动作共享的失败与回执提示。 */
export interface TaskNotifications {
  /** 失败提示：Toast 说明是什么失败，托盘给出错误码与下一步。 */
  notifyFailure: (actionLabel: string, error: unknown, taskId: string) => void;
  /** 回执提示：主文案来自回执结论，待重启/待清理给出下一步。 */
  notifyReceipt: (receipt: OperationReceipt, taskId: string) => void;
}

/**
 * 构造任务动作共享的提示函数。
 *
 * 失败与回执两种提示都从任务托盘给出下一步入口；取消类错误只打开托盘，不额外弹失败 Toast。
 *
 * @returns 引用稳定的提示函数集合
 */
export function useTaskNotifications(): TaskNotifications {
  const t = useTranslations('task');
  const rootT = useTranslations();
  const toast = useToast();

  const notifyFailure = useCallback((actionLabel: string, error: unknown, taskId: string) => {
    openTaskTray();
    if (error instanceof ApiError && error.kind === 'aborted') return;
    const taskError = toTaskError(error);
    toast({
      type: 'error',
      isAutoHide: false,
      uniqueID: 'task-failure-' + taskId,
      body: (
        <VStack gap={0.5}>
          <Text type="body" weight="semibold">{t('toastFailure', { action: actionLabel })}</Text>
          <Text type="supporting">{rootT(taskError.messageKey ?? 'errors.unknown.message')}</Text>
        </VStack>
      ),
      endContent: (
        <Button label={t('viewTasks')} variant="secondary" size="sm" onClick={openTaskTray} />
      )
    });
  }, [rootT, t, toast]);

  const notifyReceipt = useCallback((receipt: OperationReceipt, taskId: string) => {
    if (receipt.outcome === 'failed') {
      openTaskTray();
      toast({
        type: 'error',
        isAutoHide: false,
        uniqueID: 'task-failure-' + taskId,
        body: (
          <VStack gap={0.5}>
            <Text type="body" weight="semibold">{rootT(receipt.messageKey)}</Text>
            {receipt.nextStepKey !== null ? <Text type="supporting">{rootT(receipt.nextStepKey)}</Text> : null}
          </VStack>
        ),
        endContent: (
          <Button label={t('viewTasks')} variant="secondary" size="sm" onClick={openTaskTray} />
        )
      });
      return;
    }
    // 只有需要用户收尾的结论自动打开托盘；“已受理待确认”只给提示，模态层会挡住后续操作。
    if (receipt.outcome === 'pending-restart' || receipt.outcome === 'pending-cleanup' || receipt.outcome === 'cleanup-blocked') {
      openTaskTray();
    }
    toast({
      type: 'info',
      uniqueID: 'task-success-' + taskId,
      body: receipt.caveatKey !== null ? (
        <VStack gap={0.5}>
          <Text type="body">{rootT(receipt.messageKey)}</Text>
          <Text type="supporting">{rootT(receipt.caveatKey)}</Text>
        </VStack>
      ) : rootT(receipt.messageKey),
      endContent: receipt.nextStepKey !== null
        ? <Button label={t('viewTasks')} variant="secondary" size="sm" onClick={openTaskTray} />
        : undefined
    });
  }, [rootT, t, toast]);

  return useMemo(() => ({ notifyFailure, notifyReceipt }), [notifyFailure, notifyReceipt]);
}
