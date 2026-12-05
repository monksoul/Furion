'use client';

import { useTranslations } from 'next-intl';
import { Button } from '@astryxdesign/core/Button';
import { CodeBlock } from '@astryxdesign/core/CodeBlock';
import { HStack } from '@astryxdesign/core/HStack';
import { VStack } from '@astryxdesign/core/VStack';
import { Text } from '@astryxdesign/core/Text';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { formatDateTime } from '@/lib/format';
import { useLogLevelLabel } from '@/hooks/use-log-level-label';
import { AppDialog } from '@/components/common/AppDialog';
import { LogLevelBadge } from '@/components/common/LogLevelBadge';
import type { LogRow } from '@/lib/api/schemas';

/** 日志详情对话框属性 */
export interface LogDetailDialogProps {
  /** 当前查看的日志 */
  log: LogRow | null;
  /** 当前语言 */
  locale: string;
  /** 关闭回调 */
  onClose: () => void;
}

/** 日志详情对话框 */
export function LogDetailDialog({ log, locale, onClose }: LogDetailDialogProps) {
  const t = useTranslations('observe');
  const common = useTranslations('common');
  const levelLabel = useLogLevelLabel();
  return (
    <AppDialog
      isOpen={log !== null}
      onOpenChange={(open) => {
        if (!open) onClose();
      }}
      title={t('logDetailTitle')}
      subtitle={log?.category}
      size="detail"
      footer={
        <HStack gap={2} justify="end">
          <Button label={common('close')} variant="secondary" size="sm" onClick={onClose} />
        </HStack>
      }
    >
      {log !== null ? (
        <VStack gap={4}>
          <MetadataList columns={2} label={{ position: 'top' }}>
            <MetadataListItem label={t('logTime')}>
              <Text type="body" hasTabularNumbers>
                {formatDateTime(log.timestampUtc, locale)}
              </Text>
            </MetadataListItem>
            <MetadataListItem label={t('logLevel')}>
              <LogLevelBadge level={log.level} label={levelLabel(log.level)} />
            </MetadataListItem>
            <MetadataListItem label={t('logCategory')}>
              <Text type="body" maxLines={1}>
                {log.category}
              </Text>
            </MetadataListItem>
          </MetadataList>
          <VStack gap={1}>
            <Text type="label">{t('logMessage')}</Text>
            <CodeBlock
              code={log.message}
              language="plaintext"
              container="card"
              hasLanguageLabel={false}
              isWrapped
              width="100%"
            />
          </VStack>
          {log.exception !== null ? (
            <VStack gap={1}>
              <Text type="label">{t('logException')}</Text>
              <CodeBlock code={log.exception} language="plaintext" container="card" isWrapped width="100%" />
              <Text type="supporting" color="secondary">
                {t('logExceptionHint')}
              </Text>
            </VStack>
          ) : null}
        </VStack>
      ) : null}
    </AppDialog>
  );
}
