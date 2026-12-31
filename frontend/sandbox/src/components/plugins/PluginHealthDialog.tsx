'use client';

import { useTranslations } from 'next-intl';
import { HeartPulse, RefreshCw } from 'lucide-react';
import { Button } from '@astryxdesign/core/Button';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Icon } from '@astryxdesign/core/Icon';
import { HStack } from '@astryxdesign/core/HStack';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { usePluginHealth } from '@/lib/api/hooks';
import { formatDateTime } from '@/lib/format';
import { HealthChecks } from '@/components/common/health/HealthChecks';
import { AppDialog } from '@/components/common/AppDialog';

/** 插件健康详情对话框属性 */
interface PluginHealthDialogProps {
  /** 打开的插件 ID */
  pluginId: string | null;
  /** 当前语言 */
  locale: string;
  /** 打开状态变化回调 */
  onOpenChange: (open: boolean) => void;
}

/** 插件健康详情对话框 */
export function PluginHealthDialog({ pluginId, locale, onOpenChange }: PluginHealthDialogProps) {
  const t = useTranslations('plugins.attention');
  const pluginsT = useTranslations('plugins');
  const common = useTranslations('common');
  const health = usePluginHealth(pluginId);
  const payload = health.data !== undefined && health.data.pluginId === pluginId ? health.data : undefined;
  const checks = payload?.checks ?? [];
  const open = pluginId !== null;

  const close = (): void => onOpenChange(false);

  return (
    <AppDialog
      isOpen={open}
      onOpenChange={close}
      title={t('healthDialogTitle')}
      subtitle={pluginId ?? undefined}
      size="detail"
      footer={
        <HStack gap={2} justify="end">
          <Button
            label={common('refresh')}
            variant="secondary"
            size="sm"
            icon={<Icon icon={RefreshCw} size="sm" />}
            isLoading={health.isValidating}
            isDisabled={pluginId === null}
            onClick={() => void health.mutate()}
          />
          <Button label={common('close')} variant="secondary" size="sm" onClick={close} />
        </HStack>
      }
    >
      <VStack gap={3}>
        <Text type="supporting" color="secondary">
          {t('healthDialogDescription')}
        </Text>
        <HealthChecks
          variant="table"
          status={payload?.status}
          statusLabel={common('status')}
          meta={
            payload !== undefined ? (
              <Text type="supporting" color="secondary">
                {pluginsT('healthCheckedAt')}: {formatDateTime(payload.checkedAtUtc, locale)}
              </Text>
            ) : undefined
          }
          checks={checks}
          locale={locale}
          empty={
            <EmptyState
              title={pluginsT('healthEmptyTitle')}
              description={pluginsT('healthEmptyDescription')}
              icon={<Icon icon={HeartPulse} size="lg" color="secondary" />}
              isCompact
            />
          }
          error={health.error}
          isLoading={payload === undefined && (health.isLoading || health.isValidating)}
          isValidating={health.isValidating && payload !== undefined}
          hasData={payload !== undefined}
          isEmpty={payload !== undefined && checks.length === 0}
          onRetry={() => void health.mutate()}
          loadingRows={3}
          columnLabels={{
            name: t('healthCheckName'),
            status: t('healthCheckStatus'),
            description: t('healthCheckDescription'),
            duration: t('healthCheckDuration'),
          }}
        />
      </VStack>
    </AppDialog>
  );
}
