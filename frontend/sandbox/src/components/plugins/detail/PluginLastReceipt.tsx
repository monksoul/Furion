'use client';

import { useTranslations } from 'next-intl';
import { Card } from '@astryxdesign/core/Card';
import { Heading } from '@astryxdesign/core/Heading';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { useAttentionOverlays } from '@/hooks/use-attention-overlays';
import { useTasks } from '@/stores/tasks';
import { useUi } from '@/stores/ui';
import { OperationReceiptView } from '@/components/common/OperationReceiptView';

/** 控制台自身的管理槽插件标识；对它发起的生命周期操作走延迟自释放。 */
const SANDBOX_PLUGIN_ID = 'furion-sandbox';

/** 最近一次操作回执属性。 */
export interface PluginLastReceiptProps {
  /** 插件标识。 */
  pluginId: string;
  /** 当前语言。 */
  locale: string;
}

/**
 * 最近一次操作回执
 *
 * 展示该插件最近一次生命周期任务由回读得到的结论；结论与任务托盘同源，
 * 不以 HTTP 200 作为完成依据。托盘打开时由托盘独占展示，同一任务只保留一套动作。
 * 对控制台自身的操作只提示「旧副本可能需要重启回收」，不承诺当场零残留。
 */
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
      <Card padding={4}>
        <VStack gap={2}>
          <VStack gap={1}>
            <Heading level={3}>{t('receiptTitle')}</Heading>
            <Text type="supporting" color="secondary">{t('receiptDescription')}</Text>
          </VStack>
          <OperationReceiptView
            receipt={latest.receipt}
            canRestart={overlays.canRestart}
            onRestart={overlays.requestRestart}
          />
          {isSelf ? <Text type="supporting" color="secondary">{t('selfOperationHint')}</Text> : null}
        </VStack>
      </Card>
      {overlays.overlays}
    </>
  );
}
