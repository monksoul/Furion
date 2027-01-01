'use client';

import { useState, type ReactNode } from 'react';
import { useTranslations } from 'next-intl';
import { Gauge, RefreshCw } from 'lucide-react';
import { Button } from '@astryxdesign/core/Button';
import { Divider } from '@astryxdesign/core/Divider';
import { HStack } from '@astryxdesign/core/HStack';
import { Icon } from '@astryxdesign/core/Icon';
import { IconButton } from '@astryxdesign/core/IconButton';
import { Popover } from '@astryxdesign/core/Popover';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { consoleHref } from '@/lib/api/base';
import { useHostMonitor } from '@/lib/api/hooks';
import { AUTO_REFRESH_MS } from '@/lib/constants';
import { formatDateTime, formatNumber } from '@/lib/format';
import { formatBytes, formatBytesRate, formatPercent } from '@/lib/host-monitor';
import { useAdminBase } from '@/lib/location';
import { goToQueryUrl } from '@/lib/query';
import { useSession } from '@/stores/session';
import { useDocumentVisible } from '@/hooks/use-document-visible';
import { ErrorState } from '@/components/common/ErrorState';
import { LoadingSection } from '@/components/common/LoadingSection';

/** 资源下拉属性 */
export interface ResourceMenuProps {
  /** 当前语言 */
  locale: string;
}

/** 单条资源读数属性 */
interface ResourceRowProps {
  /** 指标名称 */
  label: string;
  /** 主数值 */
  value: string;
  /** 数值补充 */
  hint?: ReactNode;
}

/** 单条资源读数 */
function ResourceRow({ label, value, hint }: ResourceRowProps) {
  return (
    <HStack gap={3} justify="between" vAlign="start" wrap="wrap">
      <VStack gap={0.5}>
        <Text type="supporting" color="secondary" weight="medium">
          {label}
        </Text>
        {hint !== undefined ? (
          <Text type="supporting" color="secondary">
            {hint}
          </Text>
        ) : null}
      </VStack>
      <Text type="body" weight="semibold" hasTabularNumbers>
        {value}
      </Text>
    </HStack>
  );
}

/** 顶栏资源概览下拉 */
export function ResourceMenu({ locale }: ResourceMenuProps) {
  const t = useTranslations('commandBar');
  const hostT = useTranslations('hostMonitor');
  const common = useTranslations('common');
  const base = useAdminBase(locale);
  const canMonitor = useSession((state) => state.account?.capabilities.hostView === true);
  const visible = useDocumentVisible();
  const [isOpen, setIsOpen] = useState(false);
  const active = isOpen && visible;
  const monitor = useHostMonitor(active, active ? AUTO_REFRESH_MS : 0);
  const hardware = monitor.data?.hardware;

  if (!canMonitor) return null;

  const openResources = (): void => {
    setIsOpen(false);
    goToQueryUrl(consoleHref(base, locale, 'runtime?view=monitor'));
  };

  const processors =
    hardware === undefined
      ? undefined
      : hardware.physicalCores === null
        ? hostT('processorsLogicalOnly', { logical: formatNumber(hardware.logicalProcessors, locale) })
        : hostT('processorsSummary', {
            physical: formatNumber(hardware.physicalCores, locale),
            logical: formatNumber(hardware.logicalProcessors, locale),
          });

  const content = (
    <>
      {monitor.error !== undefined ? (
        <ErrorState
          error={monitor.error}
          onRetry={() => void monitor.mutate()}
          isRetrying={monitor.isValidating}
          compact
        />
      ) : null}
      {hardware === undefined ? (
        monitor.error === undefined ? (
          <LoadingSection rows={4} compact />
        ) : null
      ) : (
        <>
          <VStack gap={2} width="100%">
            <ResourceRow
              label={hostT('cpuUsage')}
              value={formatPercent(hardware.cpuUsagePercent, locale)}
              hint={
                <VStack gap={0.5}>
                  <Text type="supporting" color="secondary">
                    {processors}
                  </Text>
                  {hardware.cpuUsagePercent === null ? (
                    <Text type="supporting" color="secondary">
                      {hostT('sampling')}
                    </Text>
                  ) : null}
                </VStack>
              }
            />
            <Divider />
            <ResourceRow
              label={hostT('memoryUsage')}
              value={formatPercent(hardware.memoryUsagePercent, locale)}
              hint={
                hardware.usedMemoryBytes !== null && hardware.totalMemoryBytes !== null
                  ? hostT('memoryDetail', {
                      used: formatBytes(hardware.usedMemoryBytes, locale),
                      total: formatBytes(hardware.totalMemoryBytes, locale),
                    })
                  : hostT('unavailable')
              }
            />
            <Divider />
            <ResourceRow
              label={hostT('diskIo')}
              value={formatBytesRate(
                hardware.diskReadBytesPerSecond === null || hardware.diskWriteBytesPerSecond === null
                  ? null
                  : hardware.diskReadBytesPerSecond + hardware.diskWriteBytesPerSecond,
                locale,
              )}
              hint={
                hardware.diskReadBytesPerSecond === null || hardware.diskWriteBytesPerSecond === null
                  ? hostT('sampling')
                  : hostT('diskIoDetail', {
                      read: formatBytesRate(hardware.diskReadBytesPerSecond, locale),
                      write: formatBytesRate(hardware.diskWriteBytesPerSecond, locale),
                    })
              }
            />
            <Divider />
            <ResourceRow
              label={hostT('processCount')}
              value={hardware.processCount === null ? '—' : formatNumber(hardware.processCount, locale)}
              hint={hardware.processCount === null ? hostT('unavailable') : undefined}
            />
          </VStack>
          <Divider />
          <HStack justify="end">
            <Button label={t('viewAllResources')} variant="secondary" size="sm" onClick={openResources} />
          </HStack>
        </>
      )}
    </>
  );

  return (
    <Popover
      label={t('resources')}
      placement="below"
      alignment="end"
      presentation="adaptive"
      width={320}
      padding={3}
      isOpen={isOpen}
      onOpenChange={setIsOpen}
      content={
        <VStack gap={3} width="100%">
          <HStack justify="between" vAlign="center" gap={3}>
            <VStack gap={0.5}>
              <Text type="large" weight="semibold">
                {t('resources')}
              </Text>
              {hardware !== undefined ? (
                <Text type="supporting" color="secondary">
                  {hostT('sampledAt', { time: formatDateTime(hardware.sampledAtUtc, locale) })}
                </Text>
              ) : null}
            </VStack>
            <IconButton
              label={common('refresh')}
              tooltip={common('refresh')}
              variant="ghost"
              size="sm"
              isLoading={monitor.isValidating}
              icon={<Icon icon={RefreshCw} size="sm" />}
              onClick={() => void monitor.mutate()}
            />
          </HStack>
          {content}
        </VStack>
      }
    >
      <IconButton
        label={t('resources')}
        tooltip={t('resources')}
        variant="ghost"
        size="sm"
        icon={<Icon icon={Gauge} size="sm" />}
      />
    </Popover>
  );
}
