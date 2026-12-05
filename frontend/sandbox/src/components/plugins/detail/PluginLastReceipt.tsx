'use client';

import { useTranslations } from 'next-intl';
import { Heading } from '@astryxdesign/core/Heading';
import { Section } from '@astryxdesign/core/Section';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { useAttentionOverlays } from '@/hooks/use-attention-overlays';
import { useTasks } from '@/stores/tasks';
import { useUi } from '@/stores/ui';
import { OperationReceiptView } from '@/components/common/OperationReceiptView';

/** 控制台自身的管理槽插件 ID */
const SANDBOX_PLUGIN_ID = 'furion-sandbox';

/** 最近一次操作回执属性 */
export interface PluginLastReceiptProps {
  /** 插件标识 */
  pluginId: string;
  /** 当前语言 */
  locale: string;
}

/** 最近一次操作回执 */
export function PluginLastReceipt({ pluginId, locale }: PluginLastReceiptProps) {
  const t = useTranslations('plugins');
  const tasks = useTasks((state) => state.tasks);
  const trayOpen = useUi((state) => state.taskTrayOpen);
  const overlays = useAttentionOverlays(locale);
  const latest = tasks.find((task) => task.targetId === pluginId && task.receipt !== null) ?? null;
  if (latest === null || latest.receipt === null || trayOpen) return null;
  const isSelf = pluginId === SANDBOX_PLUGIN_ID;

  return (
    <>
      <Section variant="transparent" padding={4}>
        <VStack gap={2}>
          <VStack gap={1}>
            <Heading level={3} accessibilityLevel={2}>
              {t('receiptTitle')}
            </Heading>
            <Text type="supporting" color="secondary">
              {t('receiptDescription')}
            </Text>
          </VStack>
          <OperationReceiptView
            receipt={latest.receipt}
            canRestart={overlays.canRestart}
            onRestart={overlays.requestRestart}
          />
          {isSelf ? (
            <Text type="supporting" color="secondary">
              {t('selfOperationHint')}
            </Text>
          ) : null}
        </VStack>
      </Section>
      {overlays.overlays}
    </>
  );
}
