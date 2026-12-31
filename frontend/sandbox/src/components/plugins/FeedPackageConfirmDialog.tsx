'use client';

import { useRef } from 'react';
import { useTranslations } from 'next-intl';
import { ConfirmDialog } from '@/components/common/ConfirmDialog';
import type { FeedPackage } from '@/lib/api/schemas';
import type { FeedVersionActionPlan } from '@/lib/plugins/feed-package-actions';

/** 待确认的包动作 */
export interface FeedPendingAction {
  /** 目标包 */
  target: FeedPackage;
  /** 目标版本 */
  version: string;
  /** 动作计划 */
  plan: FeedVersionActionPlan;
}

/** 包动作确认框属性 */
export interface FeedPackageConfirmDialogProps {
  /** 待确认动作，空时关闭 */
  pending: FeedPendingAction | null;
  /** 打开状态变化回调 */
  onOpenChange: (open: boolean) => void;
  /** 确认执行 */
  onConfirm: () => void;
}

/** 源包安装或升级确认框 */
export function FeedPackageConfirmDialog({ pending, onOpenChange, onConfirm }: FeedPackageConfirmDialogProps) {
  const t = useTranslations('plugins.sources');
  const shownRef = useRef<FeedPendingAction | null>(pending);
  if (pending !== null) shownRef.current = pending;
  const shown = shownRef.current;

  const title = (current: FeedPendingAction): string => {
    if (current.plan.mode === 'install') return t('confirmInstallTitle');
    if (current.plan.labelKey === 'downgrade') return t('confirmDowngradeTitle');
    if (current.plan.labelKey === 'switchVersion') return t('confirmSwitchTitle');
    return t('confirmUpgradeTitle');
  };

  const description = (current: FeedPendingAction): string => {
    const { target, version, plan } = current;
    if (plan.mode === 'install') {
      return t('confirmInstallDescription', { name: target.name, version });
    }
    const installed = target.installedVersion ?? '';
    if (plan.labelKey === 'downgrade') {
      return t('confirmDowngradeDescription', { name: target.name, current: installed, version });
    }
    if (plan.labelKey === 'switchVersion') {
      return t('confirmSwitchDescription', { name: target.name, current: installed, version });
    }
    return t('confirmUpgradeDescription', { name: target.name, current: installed, version });
  };

  return (
    <ConfirmDialog
      isOpen={pending !== null}
      onOpenChange={onOpenChange}
      title={shown === null ? '' : title(shown)}
      description={shown === null ? '' : description(shown)}
      actionLabel={shown === null ? '' : t(shown.plan.labelKey)}
      onAction={onConfirm}
    />
  );
}
