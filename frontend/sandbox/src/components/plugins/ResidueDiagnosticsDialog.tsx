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

/** 残留诊断对话框属性。 */
interface ResidueDiagnosticsDialogProps {
  /** 非 null 表示打开该插件的残留诊断。 */
  pluginId: string | null;
  /** 只读展示；权限由调用方与 session 能力共同决定。 */
  canRestart: boolean;
  /** 打开状态变化的回调。 */
  onOpenChange: (open: boolean) => void;
  /** 需要重启时交由父级关闭本对话框并打开重启确认；默认不提供。 */
  onRequestRestart?: () => void;
}

/** 卸载残留诊断对话框：展示该插件的残留状态、旧版本副本与下一步。 */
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
  // 与待处理队列共享同一个 SWR key，弹层打开时不产生额外请求。
  const residue = useResidue(account?.capabilities.pluginsView === true);
  const report = pluginId === null ? undefined : residue.data?.find((entry) => entry.pluginId === pluginId);
  const open = pluginId !== null;

  const close = (): void => onOpenChange(false);

  let body: ReactNode = null;
  if (open) {
    if (report !== undefined) {
      body = <ResidueDiagnosticsReport report={report} canRestart={canRestart} />;
    } else if (residue.error !== undefined) {
      // 请求失败与“该插件没有报告”分开呈现。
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
