'use client';

import type { ReactNode } from 'react';
import { RefreshCw } from 'lucide-react';
import { Toolbar } from '@astryxdesign/core/Toolbar';
import { HStack } from '@astryxdesign/core/HStack';
import { IconButton } from '@astryxdesign/core/IconButton';
import { Icon } from '@astryxdesign/core/Icon';

/** 观测视图筛选条属性 */
export interface ObserveToolbarProps {
  /** 工具栏可访问名 */
  label: string;
  /** 起始区内容，放筛选或汇总时刻 */
  startContent?: ReactNode;
  /** 刷新按钮的可访问名 */
  refreshLabel: string;
  /** 是否正在刷新 */
  isRefreshing: boolean;
  /** 刷新 */
  onRefresh: () => void;
}

/** 观测视图筛选条：起始区内容与刷新按钮 */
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
