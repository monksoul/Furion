'use client';

import { useTranslations } from 'next-intl';
import { RotateCcw } from 'lucide-react';
import { Button } from '@astryxdesign/core/Button';
import { HStack } from '@astryxdesign/core/HStack';
import { Icon } from '@astryxdesign/core/Icon';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { restartReasonKey } from '@/lib/enums';
import type { OperationReceipt } from '@/lib/tasks/receipt';

/** 操作回执展示属性。 */
export interface OperationReceiptViewProps {
  /** 回执。 */
  receipt: OperationReceipt;
  /** 当前账号是否可以重启宿主。 */
  canRestart: boolean;
  /** 重启宿主的跳转动作。 */
  onRestart: () => void;
}

/**
 * 操作回执正文
 *
 * 展示回读结论、下一步、待重启原因、目标版本与宿主原文；
 * 待重启结论只在具备 host.restart 权限时给出直达重启入口。
 */
export function OperationReceiptView({ receipt, canRestart, onRestart }: OperationReceiptViewProps) {
  const rootT = useTranslations();
  return (
    <VStack gap={1}>
      {receipt.outcome !== 'completed' ? (
        <Text type="body">{rootT(receipt.messageKey)}</Text>
      ) : null}
      {receipt.caveatKey !== null ? (
        <Text type="supporting" color="secondary">{rootT(receipt.caveatKey)}</Text>
      ) : null}
      {receipt.nextStepKey !== null ? (
        <Text type="supporting" color="secondary">{rootT('task.nextStep')}: {rootT(receipt.nextStepKey)}</Text>
      ) : null}
      {receipt.reason !== null ? (
        <Text type="supporting" color="secondary">{rootT('task.reason')}: {rootT('plugins.attention.' + restartReasonKey(receipt.reason))}</Text>
      ) : null}
      {receipt.targetVersion !== null ? (
        <HStack gap={2} vAlign="center" wrap="wrap">
          <Text type="supporting" color="secondary">{rootT('task.targetVersion')}</Text>
          <Text type="code">{receipt.targetVersion}</Text>
        </HStack>
      ) : null}
      {receipt.detail !== null && receipt.detail.length > 0 ? (
        <Text type="supporting" color="secondary">{rootT('common.hostNote')}: {receipt.detail}</Text>
      ) : null}
      {receipt.outcome === 'pending-restart' && canRestart ? (
        <HStack gap={2}>
          <Button
            label={rootT('task.restartHostNow')}
            variant="secondary"
            size="sm"
            icon={<Icon icon={RotateCcw} size="sm" />}
            onClick={onRestart}
          />
        </HStack>
      ) : null}
    </VStack>
  );
}
