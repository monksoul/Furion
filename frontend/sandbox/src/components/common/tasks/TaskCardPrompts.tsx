'use client';

import { useTranslations } from 'next-intl';
import { Button } from '@astryxdesign/core/Button';
import { HStack } from '@astryxdesign/core/HStack';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { identityReasonKey } from '@/lib/enums';
import type { TaskRecord } from '@/stores/tasks';

/** 带字段名的一行代码文本属性 */
interface CodeLineProps {
  /** 字段名 */
  label: string;
  /** 字段值 */
  value: string;
}

/** 带字段名的一行代码文本 */
function CodeLine({ label, value }: CodeLineProps) {
  return (
    <VStack gap={0.5}>
      <Text type="supporting" color="secondary">
        {label}
      </Text>
      <Text type="code" wordBreak="break-all">
        {value}
      </Text>
    </VStack>
  );
}

/** 信任确认区属性 */
interface TaskTrustSectionProps {
  /** 任务记录 */
  task: TaskRecord;
  /** 是否具备批准信任的权限 */
  canTrust: boolean;
  /** 需要重新选择文件 */
  reselectFile: boolean;
  /** 批准并重试的回调 */
  onRetry: () => void;
}

/** 信任确认区 */
export function TaskTrustSection({ task, canTrust, reselectFile, onRetry }: TaskTrustSectionProps) {
  const t = useTranslations('task');
  const pluginsT = useTranslations('plugins');
  if (task.trust === null) return null;
  return (
    <VStack gap={1}>
      <Text type="body" weight="semibold">
        {t('trustTitle')}
      </Text>
      <Text type="supporting" color="secondary">
        {t('trustDescription')}
      </Text>
      <CodeLine label={pluginsT('signer')} value={task.trust.signer} />
      <CodeLine label={pluginsT('fingerprint')} value={task.trust.fingerprint} />
      {canTrust && !reselectFile ? (
        <HStack gap={2}>
          <Button label={t('approveAndRetry')} variant="secondary" size="sm" onClick={onRetry} />
        </HStack>
      ) : null}
      {!canTrust ? (
        <Text type="supporting" color="secondary">
          {t('trustPermissionRequired')}
        </Text>
      ) : null}
    </VStack>
  );
}

/** 身份冲突区属性 */
interface TaskIdentitySectionProps {
  /** 任务记录 */
  task: TaskRecord;
  /** 是否为托盘完整版 */
  isTray: boolean;
  /** 是否具备覆盖保留身份的权限 */
  canTrust: boolean;
  /** 需要重新选择文件 */
  reselectFile: boolean;
  /** 覆盖并重试的回调 */
  onRetry: () => void;
}

/** 身份冲突区 */
export function TaskIdentitySection({ task, isTray, canTrust, reselectFile, onRetry }: TaskIdentitySectionProps) {
  const t = useTranslations('task');
  if (task.identity === null) return null;
  return (
    <VStack gap={1}>
      <Text type="body" weight="semibold">
        {t('identityTitle')}
      </Text>
      <Text type="supporting" color="secondary">
        {t('identityDescription')}
      </Text>
      <CodeLine label={t('reason')} value={t(identityReasonKey(task.identity.reason))} />
      {isTray ? <CodeLine label={t('reasonCode')} value={task.identity.reason} /> : null}
      {canTrust && !reselectFile ? (
        <HStack gap={2}>
          <Button
            label={t('overrideAndRetry')}
            variant="secondary"
            size="sm"
            isDisabled={task.options.overrideReservedIdentity === true}
            onClick={onRetry}
          />
        </HStack>
      ) : null}
      {!canTrust ? (
        <Text type="supporting" color="secondary">
          {t('trustPermissionRequired')}
        </Text>
      ) : null}
    </VStack>
  );
}
