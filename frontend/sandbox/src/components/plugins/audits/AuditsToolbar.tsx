'use client';

import { useTranslations } from 'next-intl';
import { RefreshCw } from 'lucide-react';
import { Icon } from '@astryxdesign/core/Icon';
import { IconButton } from '@astryxdesign/core/IconButton';
import { Selector } from '@astryxdesign/core/Selector';
import { Toolbar } from '@astryxdesign/core/Toolbar';

/** 审计读取条数可选项 */
export const AUDIT_LIMITS = [50, 100, 200, 500] as const;

/** 审计读取条数类型 */
export type AuditLimit = (typeof AUDIT_LIMITS)[number];

/** 默认读取条数 100 */
export const DEFAULT_AUDIT_LIMIT: AuditLimit = 100;

/** 审计工具栏属性 */
export interface AuditsToolbarProps {
  /** 当前读取条数 */
  limit: AuditLimit;
  /** 切换读取条数 */
  onLimitChange: (limit: AuditLimit) => void;
  /** 是否正在刷新 */
  isRefreshing: boolean;
  /** 手动刷新 */
  onRefresh: () => void;
}

/** 审计工具栏：读取条数与刷新 */
export function AuditsToolbar({ limit, onLimitChange, isRefreshing, onRefresh }: AuditsToolbarProps) {
  const t = useTranslations('plugins.audits');
  const common = useTranslations('common');
  return (
    <Toolbar
      label={t('title')}
      size="sm"
      startContent={(
        <Selector
          label={t('limitLabel')}
          isLabelHidden
          options={AUDIT_LIMITS.map((value) => ({ value: String(value), label: t('limitOption', { count: value }) }))}
          value={String(limit)}
          onChange={(value) => {
            const next = AUDIT_LIMITS.find((candidate) => String(candidate) === value);
            if (next !== undefined) onLimitChange(next);
          }}
          width={160}
          size="sm"
        />
      )}
      endContent={(
        <IconButton
          label={common('refresh')}
          tooltip={common('refresh')}
          variant="ghost"
          size="sm"
          isLoading={isRefreshing}
          icon={<Icon icon={RefreshCw} size="sm" />}
          onClick={onRefresh}
        />
      )}
    />
  );
}
