'use client';

import { useTranslations } from 'next-intl';
import { Token } from '@astryxdesign/core/Token';
import { Button } from '@astryxdesign/core/Button';
import { CodeBlock } from '@astryxdesign/core/CodeBlock';
import { HStack } from '@astryxdesign/core/HStack';
import { VStack } from '@astryxdesign/core/VStack';
import { Text } from '@astryxdesign/core/Text';
import { formatDateTime } from '@/lib/format';
import { eventPayloadDisplay, eventPluginIdentity, pluginDisplayName } from '@/lib/observability';
import { useLogLevelLabel } from '@/hooks/use-log-level-label';
import { AppDialog } from '@/components/common/AppDialog';
import { LogLevelBadge } from '@/components/common/LogLevelBadge';
import type { EventRow } from '@/lib/api/schemas';

/** 事件负载对话框属性 */
export interface EventPayloadDialogProps {
  /** 当前查看的事件 */
  event: EventRow | null;
  /** 当前语言 */
  locale: string;
  /** 关闭回调 */
  onClose: () => void;
  /** 插件标识到展示名称的映射 */
  pluginNames?: ReadonlyMap<string, string>;
}

/** 事件负载对话框 */
export function EventPayloadDialog({ event, locale, onClose, pluginNames }: EventPayloadDialogProps) {
  const t = useTranslations('observe');
  const common = useTranslations('common');
  const levelLabel = useLogLevelLabel();
  const payload = eventPayloadDisplay(event?.data);
  const identity = eventPluginIdentity(event?.pluginId, event?.targetPluginId);
  return (
    <AppDialog
      isOpen={event !== null}
      onOpenChange={(open) => {
        if (!open) onClose();
      }}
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
            <Token size="sm" label={pluginDisplayName(identity.primary, pluginNames, common('hostScope'))} />
            {identity.publisher !== null ? (
              <Text type="supporting" color="secondary">
                {t('eventPublisher')}: {pluginDisplayName(identity.publisher, pluginNames, common('hostScope'))}
              </Text>
            ) : null}
            <LogLevelBadge level={event.level} label={levelLabel(event.level)} />
            <Text type="supporting" color="secondary">
              {formatDateTime(event.timestampUtc, locale)}
            </Text>
          </HStack>
          <CodeBlock
            code={payload.text ?? '—'}
            language={payload.isJson ? 'json' : 'plaintext'}
            container="card"
            hasLanguageLabel={false}
            isWrapped
            width="100%"
          />
          {payload.text !== null && !payload.isJson ? (
            <Text type="supporting" color="secondary">
              {t('eventDataPlainText')}
            </Text>
          ) : null}
        </VStack>
      ) : null}
    </AppDialog>
  );
}
