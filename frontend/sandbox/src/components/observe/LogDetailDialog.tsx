'use client';

import { useTranslations } from 'next-intl';
import { Button } from '@astryxdesign/core/Button';
import { Card } from '@astryxdesign/core/Card';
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

/** 日志详情对话框属性。 */
export interface LogDetailDialogProps {
  /** 当前查看的日志；null 表示关闭。 */
  log: LogRow | null;
  /** 当前语言，用于时间格式化。 */
  locale: string;
  /** 关闭回调。 */
  onClose: () => void;
}

/**
 * 日志详情对话框
 *
 * 展示时间、级别、分类、消息与异常首行摘要；异常内容来自后端脱敏后的结果，
 * 不显示完整请求体或令牌。
 */
export function LogDetailDialog({ log, locale, onClose }: LogDetailDialogProps) {
  const t = useTranslations('observe');
  const common = useTranslations('common');
  const levelLabel = useLogLevelLabel();
  return (
    <AppDialog
      isOpen={log !== null}
      onOpenChange={(open) => { if (!open) onClose(); }}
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
              <Text type="body" hasTabularNumbers>{formatDateTime(log.timestampUtc, locale)}</Text>
            </MetadataListItem>
            <MetadataListItem label={t('logLevel')}>
              <LogLevelBadge level={log.level} label={levelLabel(log.level)} />
            </MetadataListItem>
            <MetadataListItem label={t('logCategory')}>
              <Text type="body" maxLines={1}>{log.category}</Text>
            </MetadataListItem>
          </MetadataList>
          <VStack gap={1}>
            <Text type="label">{t('logMessage')}</Text>
            <Card variant="muted" padding={4}>
              <CodeBlock code={log.message} language="plaintext" container="section" hasLanguageLabel={false} isWrapped width="100%" />
            </Card>
          </VStack>
          {log.exception !== null ? (
            <VStack gap={1}>
              <Text type="label">{t('logException')}</Text>
              <Card variant="muted" padding={4}>
                <CodeBlock code={log.exception} language="plaintext" container="section" isWrapped width="100%" />
              </Card>
              <Text type="supporting" color="secondary">{t('logExceptionHint')}</Text>
            </VStack>
          ) : null}
        </VStack>
      ) : null}
    </AppDialog>
  );
}
