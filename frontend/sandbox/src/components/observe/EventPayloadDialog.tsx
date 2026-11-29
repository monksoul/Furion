'use client';

import { useTranslations } from 'next-intl';
import { Token } from '@astryxdesign/core/Token';
import { Button } from '@astryxdesign/core/Button';
import { Card } from '@astryxdesign/core/Card';
import { CodeBlock } from '@astryxdesign/core/CodeBlock';
import { HStack } from '@astryxdesign/core/HStack';
import { VStack } from '@astryxdesign/core/VStack';
import { Text } from '@astryxdesign/core/Text';
import { formatDateTime } from '@/lib/format';
import { eventPayloadDisplay, eventPluginIdentity } from '@/lib/observability';
import { useLogLevelLabel } from '@/hooks/use-log-level-label';
import { AppDialog } from '@/components/common/AppDialog';
import { LogLevelBadge } from '@/components/common/LogLevelBadge';
import type { EventRow } from '@/lib/api/schemas';

/** 事件负载对话框属性。 */
export interface EventPayloadDialogProps {
  /** 当前查看的事件；null 表示关闭。 */
  event: EventRow | null;
  /** 当前语言，用于时间格式化。 */
  locale: string;
  /** 关闭回调。 */
  onClose: () => void;
}

/**
 * 事件负载对话框
 *
 * 合法 JSON 按 JSON 高亮；超过 4 KiB 被截断的负载可能不是合法 JSON，
 * 此时保留原文并说明原因。
 */
export function EventPayloadDialog({ event, locale, onClose }: EventPayloadDialogProps) {
  const t = useTranslations('observe');
  const common = useTranslations('common');
  const levelLabel = useLogLevelLabel();
  const payload = eventPayloadDisplay(event?.data);
  const identity = eventPluginIdentity(event?.pluginId, event?.targetPluginId);
  return (
    <AppDialog
      isOpen={event !== null}
      onOpenChange={(open) => { if (!open) onClose(); }}
      title={t('eventData')}
      subtitle={event?.eventType}
      size="detail"
      footer={
        <HStack gap={2} justify="end">
          <Button label={common('close')} variant="secondary" size="sm" onClick={onClose} />
        </HStack>
      }
    >
      {event !== null ? (
        <VStack gap={3}>
          <HStack gap={1} vAlign="center" wrap="wrap">
            <Token size="sm" label={identity.primary ?? common('hostScope')} />
            {identity.publisher !== null ? (
              <Text type="supporting" color="secondary">{t('eventPublisher')}: {identity.publisher}</Text>
            ) : null}
            <LogLevelBadge level={event.level} label={levelLabel(event.level)} />
            <Text type="supporting" color="secondary">{formatDateTime(event.timestampUtc, locale)}</Text>
          </HStack>
          <Card variant="muted" padding={4}>
            <CodeBlock code={payload.text ?? '—'} language={payload.isJson ? 'json' : 'plaintext'} container="section" hasLanguageLabel={false} isWrapped width="100%" />
          </Card>
          {payload.text !== null && !payload.isJson ? (
            <Text type="supporting" color="secondary">{t('eventDataPlainText')}</Text>
          ) : null}
        </VStack>
      ) : null}
    </AppDialog>
  );
}
