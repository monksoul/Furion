'use client';

import type { ReactNode } from 'react';
import { useTranslations } from 'next-intl';
import { FileSearch, RefreshCw, RotateCcw } from 'lucide-react';
import { Button } from '@astryxdesign/core/Button';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { HStack } from '@astryxdesign/core/HStack';
import { Icon } from '@astryxdesign/core/Icon';
import { useResidue } from '@/lib/api/hooks';
import { useSession } from '@/stores/session';
import { needsHostRestart, ResidueDiagnosticsReport } from '@/components/plugins/residue-diagnostics-report';
import { LoadingSection } from '@/components/common/LoadingSection';
import { ErrorState } from '@/components/common/ErrorState';
import { AppDialog } from '@/components/common/AppDialog';

/** 残留诊断对话框属性 */
interface ResidueDiagnosticsDialogProps {
  /** 打开的插件 ID，null 时关闭 */
  pluginId: string | null;
  /** 是否可重启宿主 */
  canRestart: boolean;
  /** 打开状态变化回调 */
  onOpenChange: (open: boolean) => void;
  /** 点击重启按钮时的回调 */
  onRequestRestart?: () => void;
}

/** 卸载残留诊断对话框：状态、旧版本副本与下一步 */
export function ResidueDiagnosticsDialog({
  pluginId,
  canRestart,
  onOpenChange,
  onRequestRestart
}: ResidueDiagnosticsDialogProps) {
  const t = useTranslations('plugins.attention');
  const common = useTranslations('common');
  const runtimeT = useTranslations('runtime');
  const account = useSession((state) => state.account);
  // 与待处理队列共用同一个 SWR key
  const residue = useResidue(account?.capabilities.pluginsView === true);
  const report = pluginId === null ? undefined : residue.data?.find((entry) => entry.pluginId === pluginId);
  const open = pluginId !== null;

  const close = (): void => onOpenChange(false);

  let body: ReactNode = null;
  if (open) {
    if (report !== undefined) {
      body = <ResidueDiagnosticsReport report={report} canRestart={canRestart} />;
    } else if (residue.error !== undefined) {
      // 请求失败和没有报告分开显示
      body = <ErrorState error={residue.error} onRetry={() => void residue.mutate()} compact />;
    } else if (residue.isLoading) {
      body = <LoadingSection rows={3} compact />;
    } else {
      body = <EmptyState title={t('noResidueReport')} description={t('noResidueReportScopeDescription')} icon={<Icon icon={FileSearch} size="lg" color="secondary" />} isCompact />;
    }
  }

  return (
    <AppDialog
      isOpen={open}
      onOpenChange={close}
      title={t('residueDiagnosticsTitle')}
      subtitle={pluginId ?? undefined}
      size="detail"
      footer={
        <HStack gap={2} justify="end" wrap="wrap">
          <Button
            label={common('refresh')}
            variant="ghost"
            size="sm"
            icon={<Icon icon={RefreshCw} size="sm" />}
            onClick={() => void residue.mutate()}
          />
          {report !== undefined && needsHostRestart(report.status) && canRestart ? (
            <Button
              label={runtimeT('restart')}
              variant="secondary"
              size="sm"
              icon={<Icon icon={RotateCcw} size="sm" />}
              onClick={() => onRequestRestart?.()}
            />
          ) : null}
          <Button label={common('close')} variant="secondary" size="sm" onClick={close} />
        </HStack>
      }
    >
      {body}
    </AppDialog>
  );
}
