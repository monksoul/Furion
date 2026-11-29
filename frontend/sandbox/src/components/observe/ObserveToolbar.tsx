'use client';

import type { ReactNode } from 'react';
import { RefreshCw } from 'lucide-react';
import { Toolbar } from '@astryxdesign/core/Toolbar';
import { HStack } from '@astryxdesign/core/HStack';
import { IconButton } from '@astryxdesign/core/IconButton';
import { Icon } from '@astryxdesign/core/Icon';

/** 观测视图筛选条属性。 */
export interface ObserveToolbarProps {
  /** 工具栏可访问名。 */
  label: string;
  /** 起始区内容，放筛选、说明或汇总时刻。 */
  startContent?: ReactNode;
  /** 刷新按钮的可访问名。 */
  refreshLabel: string;
  /** 刷新请求是否进行中。 */
  isRefreshing: boolean;
  /** 触发一次刷新。 */
  onRefresh: () => void;
}

/**
 * 观测视图筛选条
 *
 * 无分页的观测视图共用这一条：起始区放筛选与说明，末尾固定刷新按钮；
 * 事件与日志的分页工具栏由 PagedBufferView 提供，两处视觉一致。
 */
export function ObserveToolbar({ label, startContent, refreshLabel, isRefreshing, onRefresh }: ObserveToolbarProps) {
  return (
    <Toolbar
      label={label}
      size="sm"
      startContent={startContent}
      endContent={(
        <HStack gap={2} vAlign="center">
          <IconButton
            label={refreshLabel}
            tooltip={refreshLabel}
            variant="ghost"
            size="sm"
            isLoading={isRefreshing}
            icon={<Icon icon={RefreshCw} size="sm" />}
            onClick={onRefresh}
          />
        </HStack>
      )}
    />
  );
}
